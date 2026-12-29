#!/bin/sh
set -eu
version=$1
image="ghcr.io/$(printf '%s' "$GITHUB_REPOSITORY" | tr '[:upper:]' '[:lower:]')"
for os in linux freebsd; do
  skopeo copy --all "docker://$image:$os-$GITHUB_SHA" "docker://$image:$os-v$version"
done
