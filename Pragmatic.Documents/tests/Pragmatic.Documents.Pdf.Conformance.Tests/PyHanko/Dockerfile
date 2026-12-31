# pyHanko, the validator the long-term signatures are checked against, at pinned versions: a newer one can judge a file
# that passed differently with no change of ours. Its validation script runs inside; the container stays up for the suite.
FROM python:3.12-slim
RUN pip install --no-cache-dir pyhanko==0.38.3 pyhanko-cli==0.6.0
COPY validate.py /opt/pragmatic/validate.py
WORKDIR /data
ENTRYPOINT ["sleep", "infinity"]
