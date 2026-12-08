#include <stdint.h>
#include <stddef.h>
#include <string.h>

__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_AddDSP(uintptr_t a0, int32_t a1, uintptr_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_AddFadePoint(uintptr_t a0, uint64_t a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_AddGroup(uintptr_t a0, uintptr_t a1, int32_t a2, void** a3) {
    if (a3) *a3 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Get3DAttributes(uintptr_t a0, void* a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Get3DConeOrientation(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Get3DConeSettings(uintptr_t a0, float* a1, float* a2, float* a3) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Get3DCustomRolloff(uintptr_t a0, void** a1, int* a2) {
    if (a1) *a1 = (void*)0x1000;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Get3DDistanceFilter(uintptr_t a0, void* a1, float* a2, float* a3) {
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Get3DDopplerLevel(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Get3DLevel(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Get3DMinMaxDistance(uintptr_t a0, float* a1, float* a2) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Get3DOcclusion(uintptr_t a0, float* a1, float* a2) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Get3DSpread(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetAudibility(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetChannel(uintptr_t a0, int32_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetDSP(uintptr_t a0, int32_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetDSPClock(uintptr_t a0, void* a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetDSPIndex(uintptr_t a0, uintptr_t a1, int* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetDelay(uintptr_t a0, void* a1, void* a2, void* a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetFadePoints(uintptr_t a0, uint32_t* a1, uintptr_t a2, uintptr_t a3) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetGroup(uintptr_t a0, int32_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetLowPassGain(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetMixMatrix(uintptr_t a0, uintptr_t a1, int* a2, int* a3, int32_t a4) {
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetMode(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetMute(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetName(uintptr_t a0, uintptr_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetNumChannels(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetNumDSPs(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetNumGroups(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetParentGroup(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetPaused(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetPitch(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetReverbProperties(uintptr_t a0, int32_t a1, float* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetSystemObject(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetUserData(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetVolume(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_GetVolumeRamp(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_IsPlaying(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Release(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_RemoveDSP(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_RemoveFadePoints(uintptr_t a0, uint64_t a1, uint64_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Set3DAttributes(uintptr_t a0, void* a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Set3DConeOrientation(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Set3DConeSettings(uintptr_t a0, float a1, float a2, float a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Set3DCustomRolloff(uintptr_t a0, void* a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Set3DDistanceFilter(uintptr_t a0, int32_t a1, float a2, float a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Set3DDopplerLevel(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Set3DLevel(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Set3DMinMaxDistance(uintptr_t a0, float a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Set3DOcclusion(uintptr_t a0, float a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Set3DSpread(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetCallback(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetDSPIndex(uintptr_t a0, uintptr_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetDelay(uintptr_t a0, uint64_t a1, uint64_t a2, int32_t a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetFadePointRamp(uintptr_t a0, uint64_t a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetLowPassGain(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetMixLevelsInput(uintptr_t a0, uintptr_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetMixLevelsOutput(uintptr_t a0, float a1, float a2, float a3, float a4, float a5, float a6, float a7, float a8) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetMixMatrix(uintptr_t a0, uintptr_t a1, int32_t a2, int32_t a3, int32_t a4) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetMode(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetMute(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetPan(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetPaused(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetPitch(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetReverbProperties(uintptr_t a0, int32_t a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetUserData(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetVolume(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_SetVolumeRamp(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_ChannelGroup_Stop(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_AddDSP(uintptr_t a0, int32_t a1, uintptr_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_AddFadePoint(uintptr_t a0, uint64_t a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Get3DAttributes(uintptr_t a0, void* a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Get3DConeOrientation(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Get3DConeSettings(uintptr_t a0, float* a1, float* a2, float* a3) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Get3DCustomRolloff(uintptr_t a0, void** a1, int* a2) {
    if (a1) *a1 = (void*)0x1000;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Get3DDistanceFilter(uintptr_t a0, void* a1, float* a2, float* a3) {
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Get3DDopplerLevel(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Get3DLevel(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Get3DMinMaxDistance(uintptr_t a0, float* a1, float* a2) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Get3DOcclusion(uintptr_t a0, float* a1, float* a2) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Get3DSpread(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetAudibility(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetChannelGroup(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetCurrentSound(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetDSP(uintptr_t a0, int32_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetDSPClock(uintptr_t a0, void* a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetDSPIndex(uintptr_t a0, uintptr_t a1, int* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetDelay(uintptr_t a0, void* a1, void* a2, void* a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetFadePoints(uintptr_t a0, uint32_t* a1, uintptr_t a2, uintptr_t a3) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetFrequency(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetIndex(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetLoopCount(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetLoopPoints(uintptr_t a0, uint32_t* a1, uintptr_t a2, uint32_t* a3, uintptr_t a4) {
    if (a1) *a1 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetLowPassGain(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetMixMatrix(uintptr_t a0, uintptr_t a1, int* a2, int* a3, int32_t a4) {
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetMode(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetMute(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetNumDSPs(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetPaused(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetPitch(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetPosition(uintptr_t a0, uint32_t* a1, uintptr_t a2) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetPriority(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetReverbProperties(uintptr_t a0, int32_t a1, float* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetSystemObject(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetUserData(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetVolume(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_GetVolumeRamp(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_IsPlaying(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_IsVirtual(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_RemoveDSP(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_RemoveFadePoints(uintptr_t a0, uint64_t a1, uint64_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Set3DAttributes(uintptr_t a0, void* a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Set3DConeOrientation(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Set3DConeSettings(uintptr_t a0, float a1, float a2, float a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Set3DCustomRolloff(uintptr_t a0, void* a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Set3DDistanceFilter(uintptr_t a0, int32_t a1, float a2, float a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Set3DDopplerLevel(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Set3DLevel(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Set3DMinMaxDistance(uintptr_t a0, float a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Set3DOcclusion(uintptr_t a0, float a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Set3DSpread(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetCallback(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetChannelGroup(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetDSPIndex(uintptr_t a0, uintptr_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetDelay(uintptr_t a0, uint64_t a1, uint64_t a2, int32_t a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetFadePointRamp(uintptr_t a0, uint64_t a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetFrequency(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetLoopCount(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetLoopPoints(uintptr_t a0, uint32_t a1, uintptr_t a2, uint32_t a3, uintptr_t a4) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetLowPassGain(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetMixLevelsInput(uintptr_t a0, uintptr_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetMixLevelsOutput(uintptr_t a0, float a1, float a2, float a3, float a4, float a5, float a6, float a7, float a8) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetMixMatrix(uintptr_t a0, uintptr_t a1, int32_t a2, int32_t a3, int32_t a4) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetMode(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetMute(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetPan(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetPaused(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetPitch(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetPosition(uintptr_t a0, uint32_t a1, uintptr_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetPriority(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetReverbProperties(uintptr_t a0, int32_t a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetUserData(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetVolume(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_SetVolumeRamp(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Channel_Stop(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSPConnection_GetInput(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSPConnection_GetMix(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSPConnection_GetMixMatrix(uintptr_t a0, uintptr_t a1, int* a2, int* a3, int32_t a4) {
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSPConnection_GetOutput(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSPConnection_GetType(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSPConnection_GetUserData(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSPConnection_SetMix(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSPConnection_SetMixMatrix(uintptr_t a0, uintptr_t a1, int32_t a2, int32_t a3, int32_t a4) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSPConnection_SetUserData(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_AddInput(uintptr_t a0, uintptr_t a1, void** a2, uintptr_t a3) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_DisconnectAll(uintptr_t a0, int32_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_DisconnectFrom(uintptr_t a0, uintptr_t a1, uintptr_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetActive(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetBypass(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetCPUUsage(uintptr_t a0, uint32_t* a1, uint32_t* a2) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetChannelFormat(uintptr_t a0, void* a1, int* a2, void* a3) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetDataParameterIndex(uintptr_t a0, int32_t a1, int* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetIdle(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetInfo(uintptr_t a0, uintptr_t a1, uint32_t* a2, int* a3, int* a4, int* a5) {
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    if (a4) *a4 = 0;
    if (a5) *a5 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetInput(uintptr_t a0, int32_t a1, void** a2, void** a3) {
    if (a2) *a2 = (void*)0x1000;
    if (a3) *a3 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetMeteringEnabled(uintptr_t a0, void* a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetMeteringInfo(uintptr_t a0, void* a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetNumInputs(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetNumOutputs(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetNumParameters(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetOutput(uintptr_t a0, int32_t a1, void** a2, void** a3) {
    if (a2) *a2 = (void*)0x1000;
    if (a3) *a3 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetOutputChannelFormat(uintptr_t a0, uintptr_t a1, int32_t a2, uintptr_t a3, void* a4, int* a5, void* a6) {
    if (a5) *a5 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetParameterBool(uintptr_t a0, int32_t a1, void* a2, uintptr_t a3, int32_t a4) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetParameterData(uintptr_t a0, int32_t a1, void** a2, uint32_t* a3, uintptr_t a4, int32_t a5) {
    if (a2) *a2 = (void*)0x1000;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetParameterFloat(uintptr_t a0, int32_t a1, float* a2, uintptr_t a3, int32_t a4) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetParameterInfo(uintptr_t a0, int32_t a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetParameterInt(uintptr_t a0, int32_t a1, int* a2, uintptr_t a3, int32_t a4) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetSystemObject(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetType(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetUserData(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_GetWetDryMix(uintptr_t a0, float* a1, float* a2, float* a3) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_Release(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_Reset(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_SetActive(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_SetBypass(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_SetChannelFormat(uintptr_t a0, uintptr_t a1, int32_t a2, uintptr_t a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_SetMeteringEnabled(uintptr_t a0, int32_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_SetParameterBool(uintptr_t a0, int32_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_SetParameterData(uintptr_t a0, int32_t a1, uintptr_t a2, uint32_t a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_SetParameterFloat(uintptr_t a0, int32_t a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_SetParameterInt(uintptr_t a0, int32_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_SetUserData(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_SetWetDryMix(uintptr_t a0, float a1, float a2, float a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_DSP_ShowConfigDialog(uintptr_t a0, uintptr_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Debug_Initialize(uintptr_t a0, uintptr_t a1, uintptr_t a2, uintptr_t a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_AddPolygon(uintptr_t a0, float a1, float a2, int32_t a3, int32_t a4, uintptr_t a5, int* a6) {
    if (a6) *a6 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_GetActive(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_GetMaxPolygons(uintptr_t a0, int* a1, int* a2) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_GetNumPolygons(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_GetPolygonAttributes(uintptr_t a0, int32_t a1, float* a2, float* a3, void* a4) {
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_GetPolygonNumVertices(uintptr_t a0, int32_t a1, int* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_GetPolygonVertex(uintptr_t a0, int32_t a1, int32_t a2, void* a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_GetPosition(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_GetRotation(uintptr_t a0, void* a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_GetScale(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_GetUserData(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_Release(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_Save(uintptr_t a0, uintptr_t a1, int* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_SetActive(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_SetPolygonAttributes(uintptr_t a0, int32_t a1, float a2, float a3, int32_t a4) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_SetPolygonVertex(uintptr_t a0, int32_t a1, int32_t a2, void* a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_SetPosition(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_SetRotation(uintptr_t a0, void* a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_SetScale(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Geometry_SetUserData(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Memory_GetStats(int* a0, int* a1, int32_t a2) {
    if (a0) *a0 = 0;
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Memory_Initialize(uintptr_t a0, int32_t a1, uintptr_t a2, uintptr_t a3, uintptr_t a4, uintptr_t a5) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Reverb3D_Get3DAttributes(uintptr_t a0, void* a1, float* a2, float* a3) {
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Reverb3D_GetActive(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Reverb3D_GetProperties(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Reverb3D_GetUserData(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Reverb3D_Release(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Reverb3D_Set3DAttributes(uintptr_t a0, void* a1, float a2, float a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Reverb3D_SetActive(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Reverb3D_SetProperties(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Reverb3D_SetUserData(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_GetMaxAudible(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_GetMaxAudibleBehavior(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_GetMuteFadeSpeed(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_GetName(uintptr_t a0, uintptr_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_GetNumPlaying(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_GetNumSounds(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_GetSound(uintptr_t a0, int32_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_GetSystemObject(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_GetUserData(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_GetVolume(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_Release(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_SetMaxAudible(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_SetMaxAudibleBehavior(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_SetMuteFadeSpeed(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_SetUserData(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_SetVolume(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_SoundGroup_Stop(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_AddSyncPoint(uintptr_t a0, uint32_t a1, uintptr_t a2, uintptr_t a3, void** a4) {
    if (a4) *a4 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_DeleteSyncPoint(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_Get3DConeSettings(uintptr_t a0, float* a1, float* a2, float* a3) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_Get3DCustomRolloff(uintptr_t a0, void** a1, int* a2) {
    if (a1) *a1 = (void*)0x1000;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_Get3DMinMaxDistance(uintptr_t a0, float* a1, float* a2) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetDefaults(uintptr_t a0, float* a1, int* a2) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetFormat(uintptr_t a0, void* a1, void* a2, int* a3, int* a4) {
    if (a3) *a3 = 0;
    if (a4) *a4 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetLength(uintptr_t a0, uint32_t* a1, uintptr_t a2) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetLoopCount(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetLoopPoints(uintptr_t a0, uint32_t* a1, uintptr_t a2, uint32_t* a3, uintptr_t a4) {
    if (a1) *a1 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetMode(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetMusicChannelVolume(uintptr_t a0, int32_t a1, float* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetMusicNumChannels(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetMusicSpeed(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetName(uintptr_t a0, uintptr_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetNumSubSounds(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetNumSyncPoints(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetNumTags(uintptr_t a0, int* a1, int* a2) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetOpenState(uintptr_t a0, void* a1, uint32_t* a2, void* a3, void* a4) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetSoundGroup(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetSubSound(uintptr_t a0, int32_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetSubSoundParent(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetSyncPoint(uintptr_t a0, int32_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetSyncPointInfo(uintptr_t a0, uintptr_t a1, uintptr_t a2, int32_t a3, uint32_t* a4, uintptr_t a5) {
    if (a4) *a4 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetSystemObject(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetTag(uintptr_t a0, uintptr_t a1, int32_t a2, void* a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_GetUserData(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_Lock(uintptr_t a0, uint32_t a1, uint32_t a2, void** a3, void** a4, uint32_t* a5, uint32_t* a6) {
    if (a3) *a3 = (void*)0x1000;
    if (a4) *a4 = (void*)0x1000;
    if (a5) *a5 = 0;
    if (a6) *a6 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_ReadData(uintptr_t a0, uintptr_t a1, uint32_t a2, uint32_t* a3) {
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_Release(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_SeekData(uintptr_t a0, uint32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_Set3DConeSettings(uintptr_t a0, float a1, float a2, float a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_Set3DCustomRolloff(uintptr_t a0, void* a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_Set3DMinMaxDistance(uintptr_t a0, float a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_SetDefaults(uintptr_t a0, float a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_SetLoopCount(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_SetLoopPoints(uintptr_t a0, uint32_t a1, uintptr_t a2, uint32_t a3, uintptr_t a4) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_SetMode(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_SetMusicChannelVolume(uintptr_t a0, int32_t a1, float a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_SetMusicSpeed(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_SetSoundGroup(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_SetUserData(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_Sound_Unlock(uintptr_t a0, uintptr_t a1, uintptr_t a2, uint32_t a3, uint32_t a4) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_AttachChannelGroupToPort(uintptr_t a0, uint32_t a1, uint64_t a2, uintptr_t a3, int32_t a4) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_AttachFileSystem(uintptr_t a0, uintptr_t a1, uintptr_t a2, uintptr_t a3, uintptr_t a4) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_Close(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_Create(void** a0) {
    if (a0) *a0 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_CreateChannelGroup(uintptr_t a0, uintptr_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_CreateDSP(uintptr_t a0, void* a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_CreateDSPByPlugin(uintptr_t a0, uint32_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_CreateDSPByType(uintptr_t a0, uintptr_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_CreateGeometry(uintptr_t a0, int32_t a1, int32_t a2, void** a3) {
    if (a3) *a3 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_CreateReverb3D(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_CreateSound(uintptr_t a0, uintptr_t a1, uintptr_t a2, void* a3, void** a4) {
    if (a4) *a4 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_CreateSoundGroup(uintptr_t a0, uintptr_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_CreateStream(uintptr_t a0, uintptr_t a1, uintptr_t a2, void* a3, void** a4) {
    if (a4) *a4 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_DetachChannelGroupFromPort(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_Get3DListenerAttributes(uintptr_t a0, int32_t a1, void* a2, void* a3, void* a4, void* a5) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_Get3DNumListeners(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_Get3DSettings(uintptr_t a0, float* a1, float* a2, float* a3) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetAdvancedSettings(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetCPUUsage(uintptr_t a0, float* a1, float* a2, float* a3, float* a4, float* a5) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    if (a4) *a4 = 0;
    if (a5) *a5 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetChannel(uintptr_t a0, int32_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetChannelsPlaying(uintptr_t a0, int* a1, int* a2) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetDSPBufferSize(uintptr_t a0, uint32_t* a1, int* a2) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetDSPInfoByPlugin(uintptr_t a0, uint32_t a1, void** a2) {
    if (a2) *a2 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetDefaultMixMatrix(uintptr_t a0, uintptr_t a1, uintptr_t a2, uintptr_t a3, int32_t a4) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetDriver(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetDriverInfo(uintptr_t a0, int32_t a1, uintptr_t a2, int32_t a3, void* a4, int* a5, void* a6, int* a7) {
    if (a5) *a5 = 0;
    if (a7) *a7 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetFileUsage(uintptr_t a0, void* a1, void* a2, void* a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetGeometryOcclusion(uintptr_t a0, void* a1, void* a2, float* a3, float* a4) {
    if (a3) *a3 = 0;
    if (a4) *a4 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetGeometrySettings(uintptr_t a0, float* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetMasterChannelGroup(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetMasterSoundGroup(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetNestedPlugin(uintptr_t a0, uint32_t a1, int32_t a2, uint32_t* a3) {
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetNetworkProxy(uintptr_t a0, uintptr_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetNetworkTimeout(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetNumDrivers(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetNumNestedPlugins(uintptr_t a0, uint32_t a1, int* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetNumPlugins(uintptr_t a0, uintptr_t a1, int* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetOutput(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetOutputByPlugin(uintptr_t a0, uint32_t* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetOutputHandle(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetPluginHandle(uintptr_t a0, uintptr_t a1, int32_t a2, uint32_t* a3) {
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetPluginInfo(uintptr_t a0, uint32_t a1, void* a2, uintptr_t a3, int32_t a4, uint32_t* a5) {
    if (a5) *a5 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetRecordDriverInfo(uintptr_t a0, int32_t a1, uintptr_t a2, int32_t a3, void* a4, int* a5, void* a6, int* a7, void* a8) {
    if (a5) *a5 = 0;
    if (a7) *a7 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetRecordNumDrivers(uintptr_t a0, int* a1, int* a2) {
    if (a1) *a1 = 0;
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetRecordPosition(uintptr_t a0, int32_t a1, uint32_t* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetReverbProperties(uintptr_t a0, int32_t a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetSoftwareChannels(uintptr_t a0, int* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetSoftwareFormat(uintptr_t a0, int* a1, void* a2, int* a3) {
    if (a1) *a1 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetSpeakerModeChannels(uintptr_t a0, uintptr_t a1, int* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetSpeakerPosition(uintptr_t a0, uintptr_t a1, float* a2, float* a3, void* a4) {
    if (a2) *a2 = 0;
    if (a3) *a3 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetStreamBufferSize(uintptr_t a0, uint32_t* a1, void* a2) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetUserData(uintptr_t a0, void** a1) {
    if (a1) *a1 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_GetVersion(uintptr_t a0, uint32_t* a1) {
    if (a1) *a1 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_Init(uintptr_t a0, int32_t a1, uintptr_t a2, uintptr_t a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_IsRecording(uintptr_t a0, int32_t a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_LoadGeometry(uintptr_t a0, uintptr_t a1, int32_t a2, void** a3) {
    if (a3) *a3 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_LoadPlugin(uintptr_t a0, uintptr_t a1, uint32_t* a2, uint32_t a3) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_LockDSP(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_MixerResume(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_MixerSuspend(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_PlayDSP(uintptr_t a0, uintptr_t a1, uintptr_t a2, int32_t a3, void** a4) {
    if (a4) *a4 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_PlaySound(uintptr_t a0, uintptr_t a1, uintptr_t a2, int32_t a3, void** a4) {
    if (a4) *a4 = (void*)0x1000;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_RecordStart(uintptr_t a0, int32_t a1, uintptr_t a2, int32_t a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_RecordStop(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_RegisterDSP(uintptr_t a0, void* a1, uint32_t* a2) {
    if (a2) *a2 = 0;
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_Release(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_Set3DListenerAttributes(uintptr_t a0, int32_t a1, void* a2, void* a3, void* a4, void* a5) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_Set3DNumListeners(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_Set3DRolloffCallback(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_Set3DSettings(uintptr_t a0, float a1, float a2, float a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetAdvancedSettings(uintptr_t a0, void* a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetCallback(uintptr_t a0, uintptr_t a1, uintptr_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetDSPBufferSize(uintptr_t a0, uint32_t a1, int32_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetDriver(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetFileSystem(uintptr_t a0, uintptr_t a1, uintptr_t a2, uintptr_t a3, uintptr_t a4, uintptr_t a5, uintptr_t a6, int32_t a7) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetGeometrySettings(uintptr_t a0, float a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetNetworkProxy(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetNetworkTimeout(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetOutput(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetOutputByPlugin(uintptr_t a0, uint32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetPluginPath(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetReverbProperties(uintptr_t a0, int32_t a1, void* a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetSoftwareChannels(uintptr_t a0, int32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetSoftwareFormat(uintptr_t a0, int32_t a1, uintptr_t a2, int32_t a3) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetSpeakerPosition(uintptr_t a0, uintptr_t a1, float a2, float a3, int32_t a4) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetStreamBufferSize(uintptr_t a0, uint32_t a1, uintptr_t a2) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_SetUserData(uintptr_t a0, uintptr_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_UnloadPlugin(uintptr_t a0, uint32_t a1) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_UnlockDSP(uintptr_t a0) {
    return 0;
}
__attribute__((visibility("default"))) int32_t FMOD5_System_Update(uintptr_t a0) {
    return 0;
}
