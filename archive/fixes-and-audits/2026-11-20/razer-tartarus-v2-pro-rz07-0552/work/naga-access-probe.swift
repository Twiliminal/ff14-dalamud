import IOKit.hid
print(IOHIDCheckAccess(kIOHIDRequestTypeListenEvent))
print(kIOHIDAccessTypeGranted)
