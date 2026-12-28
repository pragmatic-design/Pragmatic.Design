# jbig2enc and jbig2dec, the tools make-references.py writes and decodes the JBIG2 references with, and Apache PDFBox's
# JBIG2 decoder (jbig2-imageio), a second decoder for the cases where jbig2dec departs from T.88. Test-only; nothing
# here ships.
FROM alpine:3.22

RUN apk add --no-cache jbig2enc=0.30-r0 jbig2dec=0.20-r0 python3 py3-pillow py3-numpy openjdk21-jdk

RUN mkdir -p /tools \
 && wget -q -O /tools/jbig2-imageio.jar https://repo1.maven.org/maven2/org/apache/pdfbox/jbig2-imageio/3.0.5/jbig2-imageio-3.0.5.jar \
 && echo "d426cc8b6ac211dd5ffd120a86a65e55ae65d808c818207c1261bc1880b42653  /tools/jbig2-imageio.jar" | sha256sum -c -

COPY Decode.java make-references.py coding.py segments.py generic_cases.py symbols.py dictionaries.py symbol_cases.py /tools/

ENTRYPOINT ["python3", "/tools/make-references.py"]
