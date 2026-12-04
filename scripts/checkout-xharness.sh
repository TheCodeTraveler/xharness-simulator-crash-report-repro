#!/usr/bin/env bash
# Usage: checkout-xharness.sh <dest>  (pinned SHA; installs the SDK xharness's global.json asks for into <dest>/.dotnet)
set -euo pipefail
dest="$1"
sha="3aef03a84ca48d693e99157858c6d5d1f0b9ee57"
git init -q "$dest"
git -C "$dest" fetch -q --depth 1 https://github.com/dotnet/xharness.git "$sha"
git -C "$dest" checkout -q FETCH_HEAD
echo "xharness commit: $(git -C "$dest" rev-parse HEAD)"
(cd "$dest" && ./eng/common/dotnet.sh --version)
