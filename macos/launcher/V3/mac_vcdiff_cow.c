#include <errno.h>
#include <fcntl.h>
#include <inttypes.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/clonefile.h>
#include <sys/mman.h>
#include <sys/stat.h>
#include <sys/statvfs.h>
#include <unistd.h>
#include "xdelta3.h"

#define SOURCE_BLOCK (1U << 20)
#define COMPARE_BLOCK 4096
struct context {const uint8_t *source; xoff_t source_size; int output; uint64_t output_offset; uint64_t written; uint64_t skipped; uint64_t checked_at;};
static int source_block(xd3_stream *stream, xd3_source *source, xoff_t block) {
 struct context *c=stream->opaque; xoff_t offset=block*(xoff_t)SOURCE_BLOCK;
 source->curblkno=block;
 if(offset>=c->source_size){source->onblk=0;return 0;}
 source->curblk=c->source+offset;
 xoff_t remaining=c->source_size-offset;source->onblk=(usize_t)(remaining>SOURCE_BLOCK?SOURCE_BLOCK:remaining);return 0;
}
static int write_diff(struct context *c,const uint8_t *data,usize_t n){
 for(usize_t done=0;done<n;){
  usize_t chunk=n-done;usize_t boundary=COMPARE_BLOCK-(c->output_offset%COMPARE_BLOCK);if(chunk>boundary)chunk=boundary;
  int same=c->output_offset+(uint64_t)chunk<=c->source_size && memcmp(c->source+c->output_offset,data+done,chunk)==0;
  if(same)c->skipped+=chunk;
  else {if(c->written==0||c->written-c->checked_at>=(64ULL<<20)){struct statvfs fs;if(fstatvfs(c->output,&fs))return errno;if((uint64_t)fs.f_bavail*fs.f_frsize<(256ULL<<20))return ENOSPC;c->checked_at=c->written;}usize_t wrote=0;while(wrote<chunk){ssize_t r=pwrite(c->output,data+done+wrote,chunk-wrote,(off_t)(c->output_offset+wrote));if(r<0&&errno==EINTR)continue;if(r<=0)return errno?errno:EIO;wrote+=(usize_t)r;}c->written+=chunk;}
  done+=chunk;c->output_offset+=chunk;
 }
 return 0;
}
int main(int argc,char **argv){
 if(argc!=5){fprintf(stderr,"Usage: mac-vcdiff-cow SOURCE DELTA NEW-TEMP EXPECTED-SIZE\n");return 2;}
 struct stat ss,ds;int src=-1,delta=-1,out=-1,ret=1,created=0;void *smap=MAP_FAILED,*dmap=MAP_FAILED;char *end=NULL;
 errno=0;uint64_t expected=strtoull(argv[4],&end,10);if(errno||!*argv[4]||*end){fprintf(stderr,"Invalid expected size\n");return 2;}
 if(!strcmp(argv[1],argv[3])||lstat(argv[3],&ds)==0){fprintf(stderr,"Output must be a new separate path\n");return 2;}
 src=open(argv[1],O_RDONLY|O_NOFOLLOW);delta=open(argv[2],O_RDONLY|O_NOFOLLOW);
 if(src<0||delta<0||fstat(src,&ss)||fstat(delta,&ds)||!S_ISREG(ss.st_mode)||!S_ISREG(ds.st_mode)||ss.st_size<0||ds.st_size<=0){perror("Input");goto done;}
 if(ss.st_size){smap=mmap(NULL,(size_t)ss.st_size,PROT_READ,MAP_PRIVATE,src,0);if(smap==MAP_FAILED){perror("Source mmap");goto done;}}
 dmap=mmap(NULL,(size_t)ds.st_size,PROT_READ,MAP_PRIVATE,delta,0);if(dmap==MAP_FAILED){perror("Delta mmap");goto done;}
 if(clonefile(argv[1],argv[3],CLONE_NOFOLLOW)){perror("APFS clonefile required (no full-copy fallback)");goto done;}created=1;
 out=open(argv[3],O_RDWR|O_NOFOLLOW);if(out<0){perror("Output open");goto done;}
 struct context c={ss.st_size?smap:NULL,(xoff_t)ss.st_size,out,0,0,0,0};
 xd3_stream stream={0};xd3_config config={0};xd3_source source={0};config.getblk=source_block;config.opaque=&c;
 ret=xd3_config_stream(&stream,&config);if(ret){fprintf(stderr,"Config: %d\n",ret);goto done;}
 source.blksize=SOURCE_BLOCK;source.max_winsize=(xoff_t)ss.st_size;
 if(ss.st_size){source.curblk=c.source;source.curblkno=0;source.onblk=ss.st_size>SOURCE_BLOCK?SOURCE_BLOCK:(usize_t)ss.st_size;}
 ret=xd3_set_source_and_size(&stream,&source,(xoff_t)ss.st_size);if(ret){xd3_free_stream(&stream);goto done;}
 stream.flags|=XD3_FLUSH;usize_t supplied=0;usize_t initial=xd3_min(stream.winsize,(usize_t)ds.st_size);xd3_avail_input(&stream,dmap,initial);supplied=initial;
 for(;;){
  ret=xd3_decode_input(&stream);
  switch(ret){
  case XD3_INPUT:{usize_t n=xd3_min(stream.winsize,(usize_t)ds.st_size-supplied);if(!n){ret=xd3_close_stream(&stream);goto finish;}xd3_avail_input(&stream,(uint8_t*)dmap+supplied,n);supplied+=n;break;}
  case XD3_OUTPUT:if(c.output_offset>expected||stream.avail_out>expected-c.output_offset){ret=EINVAL;fprintf(stderr,"Decoded output exceeds manifest size\n");goto finish;}ret=write_diff(&c,stream.next_out,stream.avail_out);if(ret)goto finish;xd3_consume_output(&stream);break;
  case XD3_GOTHEADER:case XD3_WINSTART:case XD3_WINFINISH:case XD3_GETSRCBLK:break;
  default:fprintf(stderr,"Decode: %d %s\n",ret,stream.msg?stream.msg:"");goto finish;
  }
 }
 finish:
 if(ret==0&&c.output_offset!=expected){ret=EINVAL;fprintf(stderr,"Decoded size does not match manifest\n");}
 if(ret==0&&(ftruncate(out,(off_t)expected)||fsync(out))){ret=errno;perror("Output finalization");}
 if(ret)fprintf(stderr,"VCDIFF failed: %d %s\n",ret,stream.msg?stream.msg:"");
 else printf("{\"decoded_bytes\":%" PRIu64 ",\"written_bytes\":%" PRIu64 ",\"unchanged_bytes_skipped\":%" PRIu64 ",\"apfs_clone\":true}\n",c.output_offset,c.written,c.skipped);
 xd3_free_stream(&stream);
 done:
 if(out>=0)close(out);if(smap!=MAP_FAILED)munmap(smap,(size_t)ss.st_size);if(dmap!=MAP_FAILED)munmap(dmap,(size_t)ds.st_size);if(src>=0)close(src);if(delta>=0)close(delta);
 if(ret&&created)unlink(argv[3]);return ret?1:0;
}
