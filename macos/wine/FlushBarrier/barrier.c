/* SPDX-License-Identifier: LGPL-2.1-or-later
 * Replacement for the Apple branch in dlls/ntdll/unix/virtual.c.
 * Keep the helper page resident. Revoking write access to a dirty mapping
 * forces cross-CPU translation invalidation without inspecting other threads.
 */
NTSTATUS WINAPI NtFlushProcessWriteBuffers(void)
{
    static pthread_mutex_t lock = PTHREAD_MUTEX_INITIALIZER;
    static unsigned int *page;
    static size_t length;
    static int reported;
    sigset_t saved;
    NTSTATUS status = STATUS_SUCCESS;

    server_enter_uninterrupted_section( &lock, &saved );
    if (!page)
    {
        /* Rosetta can advertise a smaller page size than the host. */
        length = max( getpagesize(), 16384 );
        page = mmap( NULL, length, PROT_READ | PROT_WRITE, MAP_PRIVATE | MAP_ANON, -1, 0 );
        if (page == MAP_FAILED)
        {
            page = NULL;
            status = STATUS_NO_MEMORY;
            goto done;
        }
        if (mlock( page, length ))
        {
            munmap( page, length );
            page = NULL;
            status = STATUS_NO_MEMORY;
            goto done;
        }
    }
    else if (mprotect( page, length, PROT_READ | PROT_WRITE ))
    {
        status = STATUS_UNSUCCESSFUL;
        goto reset;
    }

    __atomic_fetch_add( page, 1u, __ATOMIC_SEQ_CST );
    if (mprotect( page, length, PROT_NONE ))
    {
        status = STATUS_UNSUCCESSFUL;
        goto reset;
    }
    __atomic_thread_fence( __ATOMIC_SEQ_CST );
    goto done;

reset:
    munlock( page, length );
    munmap( page, length );
    page = NULL;
done:
    if (status && !reported)
    {
        reported = 1;
        ERR( "Process write barrier failed, status %#x\n", status );
    }
    server_leave_uninterrupted_section( &lock, &saved );
    return status;
}
