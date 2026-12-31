# pyHanko, the validator the long-term signatures are checked against, at pinned versions: a newer one can judge a file
# that passed differently with no change of ours. Its validation script runs inside; the container stays up for the suite.
# PyMuPDF (MuPDF 1.28.7, AGPL, here only) is the second reader the encryption is checked against, and the reader whose
# character boxes positioned extraction is checked against; without its optional dependencies, which are for layout
# analysis and pull in an inference runtime the checks do not need.
FROM python:3.12-slim
RUN pip install --no-cache-dir pyhanko==0.38.3 pyhanko-cli==0.6.0
RUN pip install --no-cache-dir --no-deps pymupdf==2.3
COPY validate.py /opt/pragmatic/validate.py
COPY encryption.py /opt/pragmatic/encryption.py
COPY extraction.py /opt/pragmatic/extraction.py
COPY saslprep_tables.py /opt/pragmatic/saslprep_tables.py
WORKDIR /data
ENTRYPOINT ["sleep", "infinity"]
