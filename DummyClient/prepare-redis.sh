#!/usr/bin/env bash
set -euo pipefail

script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
tool_dir="$script_dir/temp-build/redis-tool"
mkdir -p "$tool_dir"
cd "$tool_dir"
apt-get download redis-server redis-tools libjemalloc2 liblzf1
for package in redis-server*.deb redis-tools*.deb libjemalloc2*.deb liblzf1*.deb; do
    dpkg-deb --extract "$package" extracted
done
LD_LIBRARY_PATH="$tool_dir/extracted/usr/lib/x86_64-linux-gnu${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
    "$tool_dir/extracted/usr/bin/redis-server" --version
