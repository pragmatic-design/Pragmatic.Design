# Mustang (mustangproject.org, Apache-2.0), the open Factur-X / ZUGFeRD / XRechnung validator: its command line checks
# the PDF/A-3 file with veraPDF, the XMP's fx schema against the attachment, and the XML against the schema and the
# EN 16931 schematron. The Java runtime is pinned by digest, the jar by version and by the SHA-256 its GitHub release
# publishes: a newer Mustang can add rules, and a file that passed would then fail with no change of ours.
FROM eclipse-temurin:21-jre-noble@sha256:24993b031606539deb2743c4623a63285995177fcabbf8f99378a241dddab5f7
ARG MUSTANG_VERSION=2.27.0
ARG MUSTANG_SHA256=731ec37f62048202ca28b0d05c4e66ec96363acd547ae0c39fec1d979a83bb70
RUN curl -fsSL -o /opt/mustang.jar "https://github.com/ZUGFeRD/mustangproject/releases/download/core-${MUSTANG_VERSION}/Mustang-CLI-${MUSTANG_VERSION}.jar" \
 && echo "${MUSTANG_SHA256}  /opt/mustang.jar" | sha256sum -c -
WORKDIR /data
ENTRYPOINT ["sleep", "infinity"]
