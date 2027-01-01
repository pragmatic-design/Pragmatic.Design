// OpenJPEG alone, without ImageMagick around it: decodes the JP2 file it is given from memory, as many times as it is
// told, each decode in a window of counting.c, and prints one line per window: bytes allocated, blocks, bytes still held,
// the most held at once, and the width decoded. The file is read before the first window; the stream, the codec, the
// image and everything OpenJPEG allocates to decode are inside it. Test-only; nothing here ships.
#include <openjpeg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

void counting_begin(void);
int counting_end(long long *result);

typedef struct
{
    const unsigned char *data;
    OPJ_SIZE_T size;
    OPJ_SIZE_T at;
} source;

static OPJ_SIZE_T read_from(void *buffer, OPJ_SIZE_T count, void *user)
{
    source *s = user;
    if (s->at >= s->size)
        return (OPJ_SIZE_T)-1;
    OPJ_SIZE_T left = s->size - s->at;
    OPJ_SIZE_T taken = count < left ? count : left;
    memcpy(buffer, s->data + s->at, taken);
    s->at += taken;
    return taken;
}

static OPJ_OFF_T skip_in(OPJ_OFF_T count, void *user)
{
    source *s = user;
    if (count < 0)
        return -1;
    OPJ_SIZE_T left = s->size - s->at;
    OPJ_SIZE_T skipped = (OPJ_SIZE_T)count < left ? (OPJ_SIZE_T)count : left;
    s->at += skipped;
    return (OPJ_OFF_T)skipped;
}

static OPJ_BOOL seek_to(OPJ_OFF_T offset, void *user)
{
    source *s = user;
    if (offset < 0 || (OPJ_SIZE_T)offset > s->size)
        return OPJ_FALSE;
    s->at = (OPJ_SIZE_T)offset;
    return OPJ_TRUE;
}

static int decode(const unsigned char *data, OPJ_SIZE_T size)
{
    source s = {data, size, 0};
    opj_stream_t *stream = opj_stream_create(OPJ_J2K_STREAM_CHUNK_SIZE, OPJ_TRUE);
    opj_stream_set_user_data(stream, &s, NULL);
    opj_stream_set_user_data_length(stream, size);
    opj_stream_set_read_function(stream, read_from);
    opj_stream_set_skip_function(stream, skip_in);
    opj_stream_set_seek_function(stream, seek_to);

    opj_codec_t *codec = opj_create_decompress(OPJ_CODEC_JP2);
    opj_dparameters_t parameters;
    opj_set_default_decoder_parameters(&parameters);
    opj_image_t *image = NULL;
    int width = -1;
    if (opj_setup_decoder(codec, &parameters) && opj_read_header(stream, codec, &image) && opj_decode(codec, stream, image)
        && opj_end_decompress(codec, stream))
        width = (int)(image->x1 - image->x0);

    opj_image_destroy(image);
    opj_destroy_codec(codec);
    opj_stream_destroy(stream);
    return width;
}

int main(int argc, char **argv)
{
    if (argc != 3)
    {
        fprintf(stderr, "usage: opj-count <file.jp2> <windows>\n");
        return 2;
    }

    FILE *file = fopen(argv[1], "rb");
    if (file == NULL)
    {
        fprintf(stderr, "%s: cannot open\n", argv[1]);
        return 2;
    }
    fseek(file, 0, SEEK_END);
    long size = ftell(file);
    fseek(file, 0, SEEK_SET);
    unsigned char *data = malloc((size_t)size);
    if (data == NULL || fread(data, 1, (size_t)size, file) != (size_t)size)
    {
        fprintf(stderr, "%s: cannot read\n", argv[1]);
        return 2;
    }
    fclose(file);

    int windows = atoi(argv[2]);
    for (int w = 0; w < windows; w++)
    {
        long long counted[4];
        counting_begin();
        int width = decode(data, (OPJ_SIZE_T)size);
        if (counting_end(counted) != 0)
        {
            fprintf(stderr, "the counting table filled\n");
            return 1;
        }
        printf("%lld %lld %lld %lld %d\n", counted[0], counted[1], counted[2], counted[3], width);
    }

    free(data);
    return 0;
}
