#!/usr/bin/env bash
# Prints the version of the next release, or nothing when this commit is released already.
# That is the version in TirelessDuty.csproj, or the newest release with its last number raised.
set -euo pipefail

if git tag --points-at HEAD | grep -qE '^v[0-9.]+$'; then
  exit 0
fi

wanted=$(grep -oP '<Version>\K[^<]+' TirelessDuty/TirelessDuty.csproj)
newest=$(git tag --list | grep -oP '^v\K[0-9]+(\.[0-9]+){3}$' | sort -V | tail -1 || true)
# The tag may be on a commit outside of this history that has the same files.
if [ -n "$newest" ] && git diff --quiet "v$newest" HEAD -- . ':!.github' ':!*.md'; then
  exit 0
fi

if [ -z "$newest" ] || { [ "$wanted" != "$newest" ] && [ "$(printf '%s\n' "$wanted" "$newest" | sort -V | tail -1)" = "$wanted" ]; }; then
  echo "$wanted"
else
  echo "${newest%.*}.$((${newest##*.} + 1))"
fi
