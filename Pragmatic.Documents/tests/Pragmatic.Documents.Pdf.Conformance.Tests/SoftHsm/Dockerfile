# SoftHSM, a PKCS#11 token in software, beside the .NET runtime the PKCS#11 sample runs on: PKCS#11 is a library loaded
# into the signing process, so the sample runs here, next to the token, from the suite's output mounted read-only.
# OpenSC's pkcs11-tool makes the key in the token and stores the certificate. Versions pinned to what Ubuntu 24.04 ships.
FROM mcr.microsoft.com/dotnet/runtime:10.0.16-noble
RUN apt-get update \
 && apt-get install -y --no-install-recommends softhsm2=2.6.1-2.2ubuntu3 opensc=0.25.0~rc1-1ubuntu0.2 \
 && rm -rf /var/lib/apt/lists/*
# Pkcs11Interop 5.3 loads the PKCS#11 module through dlopen from "libdl", a name glibc 2.34 and later ship only with the
# development files: the runtime library is libdl.so.2. Any host running the sample on such a distribution needs this name.
RUN ln -s "$(ldconfig -p | awk '/libdl\.so\.2 /{print $NF; exit}')" /usr/lib/libdl.so
WORKDIR /data
ENTRYPOINT ["sleep", "infinity"]
