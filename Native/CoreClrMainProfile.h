// Opt-in, bounded native sampling of the game/UI thread. No signal handlers,
// managed allocations or log-pipe writes occur while the thread is suspended.
#include <pthread.h>
#include <mach/mach_time.h>
#include <mach/vm_map.h>
#include <mach/arm/thread_status.h>
#include <sys/time.h>
#include <stdatomic.h>

volatile uint32_t ral_profile_main_arm = 0;
static pthread_t ral_profile_worker;
static thread_t ral_profile_target;
static atomic_bool ral_profile_stop;
static int ral_profile_started;
static unsigned ral_profile_sequence;
static FILE* ral_profile_file;

static uintptr_t ral_profile_strip(uintptr_t address)
{
    uintptr_t value;
    __asm__ volatile("mov x16, x30\n mov x30, %1\n hint #7\n mov %0, x30\n mov x30, x16"
                     : "=r"(value) : "r"(address) : "x16", "x30");
    return value;
}
static void* ral_profile_run(void* unused)
{
    (void)unused;
    pthread_set_qos_class_self_np(QOS_CLASS_UTILITY, 0);
    while (!atomic_load(&ral_profile_stop) && !__atomic_load_n(&ral_profile_main_arm, __ATOMIC_ACQUIRE)) usleep(20000);
    if (!atomic_load(&ral_profile_stop)) {
        mach_timebase_info_data_t tb; mach_timebase_info(&tb);
        struct timeval wall; gettimeofday(&wall, NULL);
        struct { char magic[8]; uint32_t version, recordBytes, numerator, denominator; uint64_t startMach, startUnixUs; uint32_t pid, maxFrames; }
            header = {{'R','A','L','S','T','K','0','1'}, 1, 528, tb.numer, tb.denom, mach_absolute_time(), (uint64_t)wall.tv_sec*1000000+wall.tv_usec, (uint32_t)getpid(), 64};
        fwrite(&header, sizeof(header), 1, ral_profile_file);
        uint64_t deadline=header.startMach+(uint64_t)(120.0*1000000000.0*tb.denom/tb.numer);
        for (unsigned index=0;index<6000 && !atomic_load(&ral_profile_stop) && mach_absolute_time()<deadline;index++) {
            struct { uint64_t time; uint32_t count, pauseUs; uint64_t pc[64]; } sample = {0};
            sample.time=mach_absolute_time();
            if (thread_suspend(ral_profile_target)==KERN_SUCCESS) {
                arm_thread_state64_t state;
                mach_msg_type_number_t size=ARM_THREAD_STATE64_COUNT;
                if (thread_get_state(ral_profile_target,ARM_THREAD_STATE64,(thread_state_t)&state,&size)==KERN_SUCCESS) {
                    uintptr_t sp=arm_thread_state64_get_sp(state),fp=arm_thread_state64_get_fp(state);
                    sample.pc[sample.count++]=ral_profile_strip(arm_thread_state64_get_pc(state));
                    while(sample.count<64 && fp>=sp && fp<sp+32*1024*1024 && !(fp&15)) {
                        uintptr_t frame[2]; vm_size_t read=0;
                        if(vm_read_overwrite(mach_task_self(),(vm_address_t)fp,sizeof(frame),(vm_address_t)frame,&read)!=KERN_SUCCESS || read!=sizeof(frame))break;
                        uintptr_t address=ral_profile_strip(frame[1]);
                        if(!address)break;
                        sample.pc[sample.count++]=address;
                        if(frame[0]<=fp)break;
                        fp=frame[0];
                    }
                }
                // Always resume before allocating, touching stdio, or sleeping.
                thread_resume(ral_profile_target);
            }
            sample.pauseUs=(uint32_t)((mach_absolute_time()-sample.time)*(double)tb.numer/tb.denom/1000.0);
            fwrite(&sample,sizeof(sample),1,ral_profile_file);
            usleep(20000);
        }
    }
    fclose(ral_profile_file);ral_profile_file=NULL;
    __atomic_store_n(&ral_profile_main_arm,2,__ATOMIC_RELEASE);
    return NULL;
}
static void ral_profile_main_start(void)
{
    const char* enabled=getenv("RAL_PROFILE_MAIN");
    if(ral_profile_started || !enabled || strcmp(enabled,"1"))return;
    char name[128];snprintf(name,sizeof(name),".pocket-main-%d-%u.samples",getpid(),++ral_profile_sequence);
    ral_profile_file=fopen(name,"wb");if(!ral_profile_file)return;
    setvbuf(ral_profile_file,NULL,_IOFBF,128*1024);
    ral_profile_target=mach_thread_self();atomic_store(&ral_profile_stop,0);
    __atomic_store_n(&ral_profile_main_arm,0,__ATOMIC_RELEASE);
    if(pthread_create(&ral_profile_worker,NULL,ral_profile_run,NULL)) {fclose(ral_profile_file);ral_profile_file=NULL;mach_port_deallocate(mach_task_self(),ral_profile_target);return;}
    ral_profile_started=1;
    fprintf(stderr,"RAL bounded main-thread sampler waiting: %s\n",name);
}
static void ral_profile_main_stop(void)
{
    if(!ral_profile_started)return;
    atomic_store(&ral_profile_stop,1);pthread_join(ral_profile_worker,NULL);
    mach_port_deallocate(mach_task_self(),ral_profile_target);ral_profile_started=0;
}
