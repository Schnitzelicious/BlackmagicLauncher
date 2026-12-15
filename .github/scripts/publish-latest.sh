#!/usr/bin/env bash
set -euo pipefail

# Publish only the current head of the corresponding development branch.
# A failed build never reaches this job. A re-run of an old commit cannot replace newer binaries.
tag=launcher-latest
branch="$1"
source="$2"
name="$3"
repo="$GITHUB_REPOSITORY"
export GH_REPO="$repo"
case "$branch:$name" in
  windows:SchnitzelMagicLauncher.exe|macos:SchnitzelMagicLauncher.dmg) ;;
  *) echo "Unsupported release target" >&2; exit 1 ;;
esac
test "$GITHUB_REF" = "refs/heads/$branch"
test -s "$source"
current_head() { gh api "repos/$repo/git/ref/heads/$branch" --jq .object.sha; }
if [ "$(current_head)" != "$GITHUB_SHA" ]; then
  echo "Skipping outdated build."
  exit 0
fi

# Both platform jobs may reach the first release at the same time.
if ! gh release view "$tag" >/dev/null 2>&1; then
  if ! gh release create "$tag" --target "$GITHUB_SHA" --title "SchnitzelMagicLauncher – Latest" --latest --notes "Rolling development builds. Each platform asset is independently refreshed after successful build and regression checks. Asset labels identify the source commit; the fixed release tag is not a shared source version."; then
    gh release view "$tag" >/dev/null
  fi
fi
release_json() { gh api "repos/$repo/releases/tags/$tag"; }
asset_id() { release_json | jq -r --arg name "$1" '.assets[] | select(.name == $name) | .id'; }
rename_asset() { gh api --method PATCH "repos/$repo/releases/assets/$1" -f "name=$2" -f "label=$3" >/dev/null; }
delete_asset() { gh api --method DELETE "repos/$repo/releases/assets/$1" >/dev/null; }

# Upload under a unique temporary name before touching the previous download.
# GitHub has no atomic asset replacement, so preserve the old asset for rollback.
tmp="$(mktemp -d)"
stage="pending-${GITHUB_RUN_ID}-${GITHUB_RUN_ATTEMPT}-$name"
backup="backup-${GITHUB_RUN_ID}-${GITHUB_RUN_ATTEMPT}-$name"
old_id=""
new_id=""
swapped=0
cleanup() {
  result=$?
  trap - EXIT
  if [ "$result" -ne 0 ] && [ "$swapped" -eq 0 ]; then
    canonical="$(asset_id "$name" || true)"
    if [ -n "$old_id" ] && [ -z "$canonical" ]; then
      rename_asset "$old_id" "$name" "$old_label" || echo "Rollback failed; previous file is retained as $backup" >&2
    fi
    if [ -n "$new_id" ] && [ "$(asset_id "$stage" || true)" = "$new_id" ]; then
      delete_asset "$new_id" || true
    fi
  fi
  rm -rf "$tmp"
  exit "$result"
}
trap cleanup EXIT
cp "$source" "$tmp/$stage"
gh release upload "$tag" "$tmp/$stage"
new_id="$(asset_id "$stage")"
test -n "$new_id"
metadata="$(release_json | jq -c --arg name "$stage" '.assets[] | select(.name == $name)')"
test "$(jq -r .state <<<"$metadata")" = uploaded
test "$(jq -r .size <<<"$metadata")" = "$(stat -c %s "$source")"
digest="$(jq -r '.digest // empty' <<<"$metadata")"
if [ -n "$digest" ]; then
  test "$digest" = "sha256:$(sha256sum "$source" | cut -d' ' -f1)"
fi
if [ "$(current_head)" != "$GITHUB_SHA" ]; then
  delete_asset "$new_id"
  echo "Skipping outdated build after upload."
  exit 0
fi
old="$(release_json | jq -c --arg name "$name" '.assets[] | select(.name == $name)')"
if [ -n "$old" ]; then
  old_id="$(jq -r .id <<<"$old")"
  old_label="$(jq -r '.label // ""' <<<"$old")"
  rename_asset "$old_id" "$backup" "$old_label"
fi
rename_asset "$new_id" "$name" "$branch · commit ${GITHUB_SHA:0:12} · build $GITHUB_RUN_NUMBER"
swapped=1
if [ -n "$old_id" ]; then
  delete_asset "$old_id"
fi
echo "Published https://github.com/$repo/releases/download/$tag/$name"
