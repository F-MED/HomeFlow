FROM postgres:17-alpine
RUN apk add --no-cache restic rclone
COPY nightly.sh /opt/nightly.sh
ENTRYPOINT ["/bin/sh","/opt/nightly.sh"]
