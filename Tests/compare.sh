#!/bin/zsh
set -euo pipefail
cd "${0:A:h:h}"
for variant in original optimized optimized original original optimized; do
  echo "$variant"
  "build/bench/run-$variant" "build/bench/$variant.sha256"
  if [[ $variant == optimized ]]; then cmp build/bench/{original,optimized}.sha256; fi
done
echo 'All frame digests match.'
