#include <stdint.h>

typedef struct {
    void* read_func;
    void* seek_func;
    void* close_func;
} tf_callbacks;

int tf_open_callbacks(void* datasource, void** file, tf_callbacks io) {
    if (file) *file = (void*)0;
    return -1;
}

int tf_fopen(const char* fname, void** file) {
    if (file) *file = (void*)0;
    return -1;
}

int tf_close(void* file) {
    return 0;
}

int tf_hasaudio(void* file) { return 0; }
int tf_hasvideo(void* file) { return 0; }

void tf_videoinfo(void* file, int* width, int* height, double* fps) {
    if (width) *width = 0;
    if (height) *height = 0;
    if (fps) *fps = 30.0;
}

void tf_audioinfo(void* file, int* channels, int* samplerate) {
    if (channels) *channels = 2;
    if (samplerate) *samplerate = 44100;
}

int tf_eos(void* file) { return 1; }
void tf_reset(void* file) {}
int tf_readvideo(void* file, void* buffer, int numframes) { return 0; }
int tf_readaudio(void* file, void* buffer, int length) { return 0; }
