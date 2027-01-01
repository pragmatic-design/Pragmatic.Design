# The .NET runtime with counting.c preloaded into every process, for `jpeg2000-memory` (Jpeg2000Memory), and opj-count:
# OpenJPEG 2.5.4, the version the JPEG 2000 references are made with, built from its source and linked into a harness that
# decodes under the same count. The benchmark's published output is mounted at /app. Test-only; nothing here ships.

# Built on the image it runs on, so both link against the same glibc.
FROM mcr.microsoft.com/dotnet/runtime:10.0.16-noble AS build
RUN apt-get update \
 && apt-get install -y --no-install-recommends gcc libc6-dev make cmake curl ca-certificates \
 && rm -rf /var/lib/apt/lists/*
WORKDIR /src
COPY counting.c opj-count.c ./
# The soname lets opj-count's reference to the library resolve to the copy already preloaded, not load a second counter.
RUN gcc -O2 -fPIC -shared -Wl,-soname,libcounting.so -o libcounting.so counting.c -lpthread
RUN curl -sSL -o openjpeg.tar.gz https://github.com/uclouvain/openjpeg/archive/refs/tags/v2.5.4.tar.gz \
 && echo "a695fbe19c0165f295a8531b1e4e855cd94d0875d2f88ec4b61080677e27188a  openjpeg.tar.gz" | sha256sum -c - \
 && tar -xzf openjpeg.tar.gz \
 && cmake -S openjpeg-2.5.4 -B openjpeg-build -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=OFF -DBUILD_CODEC=OFF \
 && cmake --build openjpeg-build -j \
 && cmake --install openjpeg-build --prefix /opt/openjpeg
# OpenJPEG linked in statically, so its allocations go to the C library that counting.c stands in front of.
RUN gcc -O2 -I/opt/openjpeg/include/openjpeg-2.5 -o opj-count opj-count.c /opt/openjpeg/lib/libopenjp2.a -L. -lcounting -Wl,-rpath,/usr/local/lib -lm -lpthread

FROM mcr.microsoft.com/dotnet/runtime:10.0.16-noble
COPY --from=build /src/libcounting.so /usr/local/lib/libcounting.so
COPY --from=build /src/opj-count /usr/local/bin/opj-count
ENV LD_PRELOAD=/usr/local/lib/libcounting.so
# Every method compiled once, fully, during the warm-up: a tier-up or an on-stack replacement inside a window would put the
# JIT's own allocations on the decoding thread.
ENV DOTNET_TieredCompilation=0
WORKDIR /app
ENTRYPOINT ["dotnet", "/app/Pragmatic.Imaging.Comparison.Benchmarks.dll", "jpeg2000-memory"]
