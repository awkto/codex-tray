#!/usr/bin/env bash
# Publish this private GitHub repo's Debian release using the existing signed APT indexes.
# Run as altanc on pro.dnsif.ca after release CI, or hourly from cron.
set -euo pipefail
POOL=/var/www/apt.pro.dnsif.ca/pool/main
TAG=$(gh release list -R awkto/codex-tray --limit 1 --json tagName --jq '.[0].tagName')
[[ "$TAG" =~ ^v[0-9]+\.[0-9]+\.[0-9]+$ ]] || exit 0
ASSET="codex-tray_${TAG#v}_all.deb"
if [ ! -f "$POOL/$ASSET" ]; then
    STAGE=$(mktemp -d)
    trap 'rm -rf "$STAGE"' EXIT
    gh release download "$TAG" -R awkto/codex-tray -p "$ASSET" -p linux-assets.sha256 -D "$STAGE"
    (cd "$STAGE" && sha256sum --check --ignore-missing linux-assets.sha256)
    install -m 0644 "$STAGE/$ASSET" "$POOL/$ASSET"
fi
# Includes every package in pool/main, including codex-tray, in both architecture indexes.
bash /home/altanc/git/linux-package-repo/publish.sh
