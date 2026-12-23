# libaom's encoder and decoder, the decoder printing the syntax it reads (syntax_dump.h): the tools
# make-references.py writes the AV1 references with. Test-only; nothing here ships.
FROM debian:bookworm-slim

RUN apt-get update \
 && apt-get install -y --no-install-recommends ca-certificates git cmake make gcc g++ python3 python3-pil ffmpeg \
 && rm -rf /var/lib/apt/lists/*

RUN git clone --quiet --depth 1 --branch v3.13.1 https://aomedia.googlesource.com/aom /aom \
 && test "$(git -C /aom rev-parse HEAD)" = d772e334cc724105040382a977ebb10dfd393293

COPY syntax_dump.h insert-hooks.py /tools/
RUN python3 /tools/insert-hooks.py /aom \
 && cmake -S /aom -B /build -DAOM_TARGET_CPU=generic -DCMAKE_BUILD_TYPE=Release -DENABLE_TESTS=0 -DENABLE_DOCS=0 \
 && cmake --build /build --parallel 8 --target aomenc aomdec aom \
 && cp /build/aomenc /build/aomdec /usr/local/bin/

COPY gen-cdfs.c gen-scans.c gen-itx.c gen-qm.c /tools/
RUN gcc -O1 -I/aom -I/build -o /usr/local/bin/gen-cdfs /tools/gen-cdfs.c /build/libaom.a -lm -lpthread \
 && gcc -O1 -I/aom -I/build -o /usr/local/bin/gen-scans /tools/gen-scans.c /build/libaom.a -lm -lpthread \
 && gcc -O1 -I/aom -I/build -o /usr/local/bin/gen-itx /tools/gen-itx.c /build/libaom.a -lm -lpthread \
 && gcc -O1 -I/aom -I/build -o /usr/local/bin/gen-qm /tools/gen-qm.c /build/libaom.a -lm -lpthread

# libavif's avifdec over dav1d, a decoder independent of libaom, and with libavif's own YUV to RGB conversion (no
# libyuv): the RGB the AVIF references are compared with.
RUN apt-get update \
 && apt-get install -y --no-install-recommends libdav1d-dev libpng-dev zlib1g-dev libjpeg-dev pkg-config \
 && rm -rf /var/lib/apt/lists/* \
 && git clone --quiet --depth 1 --branch v1.4.2 https://github.com/AOMediaCodec/libavif /libavif \
 && test "$(git -C /libavif rev-parse HEAD)" = c5240fc79fe5c2407e10afd35f5505ef6333ea49 \
 && cmake -S /libavif -B /libavif-build -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=OFF -DAVIF_CODEC_DAV1D=SYSTEM \
      -DAVIF_LIBYUV=OFF -DAVIF_LIBSHARPYUV=OFF -DAVIF_LIBXML2=OFF -DAVIF_JPEG=SYSTEM -DAVIF_ZLIBPNG=SYSTEM -DAVIF_BUILD_APPS=ON \
 && cmake --build /libavif-build --parallel 8 --target avifdec \
 && cp /libavif-build/avifdec /usr/local/bin/

COPY make-references.py /tools/

ENTRYPOINT ["python3", "/tools/make-references.py"]
