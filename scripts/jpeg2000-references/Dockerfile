# OpenJPEG's opj_compress and opj_decompress, the tools make-references.py writes and decodes the JPEG 2000 references
# with. Test-only; nothing here ships.
FROM alpine:3.22

RUN apk add --no-cache openjpeg-tools=2.5.4-r1 python3 py3-pillow py3-numpy

COPY make-references.py /tools/

ENTRYPOINT ["python3", "/tools/make-references.py"]
