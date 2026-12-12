#!/usr/bin/env bash
#
# Verifies that `dotnet pack` produced exactly the packages this repository
# publishes, at the version named by a release tag, with each target's assembly,
# docs and symbols and the repository metadata a debugger needs.
#
#   eng/verify-release-packages.sh v1.2.3 ./packages

set -euo pipefail

readonly PACKAGE_IDS=(QuickCheck QuickCheck.Xunit.v3)
readonly TARGETS=(net9.0 net10.0 net11.0)
readonly RELEASE_URL="https://github.com/rabuckley/quickcheck-dotnet/releases/tag"

if [ "$#" -ne 2 ]; then
  echo "usage: ${0##*/} <tag> <package-directory>" >&2
  exit 2
fi

readonly tag="$1"
readonly directory="$2"
readonly version="${tag#v}"

expected="$(
  for id in "${PACKAGE_IDS[@]}"; do
    echo "$id.$version.nupkg"
    echo "$id.$version.snupkg"
  done | sort
)"

packed="$(
  find "$directory" -maxdepth 1 -type f \( -name '*.nupkg' -o -name '*.snupkg' \) |
    sed 's#.*/##' | sort
)"

if [ "$expected" != "$packed" ]; then
  echo "the packed files do not match tag $tag:" >&2
  diff --unified=0 --label expected --label packed \
    <(echo "$expected") <(echo "$packed") >&2 || true
  exit 1
fi

verify_asset() {
  local package="$1" path="$2"
  if ! unzip -Z1 "$directory/$package" "$path" >/dev/null 2>&1; then
    echo "$package is missing $path" >&2
    exit 1
  fi
}

for id in "${PACKAGE_IDS[@]}"; do
  for target in "${TARGETS[@]}"; do
    verify_asset "$id.$version.nupkg" "lib/$target/$id.dll"
    verify_asset "$id.$version.nupkg" "lib/$target/$id.xml"
    verify_asset "$id.$version.snupkg" "lib/$target/$id.pdb"
  done

  # `PublishRepositoryUrl` derives the repository url from the git remote at pack
  # time. A remote SourceLink cannot map to a host drops the url and keeps the
  # commit, so the package still validates and installs but cannot be stepped
  # into; check both attributes rather than the element's presence.
  nuspec="$(unzip -p "$directory/$id.$version.nupkg" "$id.nuspec")"
  repository="$(grep -o '<repository [^>]*>' <<<"$nuspec" || true)"

  if ! grep -q 'url="https://' <<<"$repository" ||
    ! grep -q 'commit="[0-9a-f]\{40\}"' <<<"$repository"; then
    echo "$id.$version.nupkg is not source-linked, its repository metadata is" \
      "\"$repository\"" >&2
    exit 1
  fi

  # `PackageReleaseNotes` is set by the publish workflow, so a package built any
  # other way reaches this check with the element missing entirely.
  notes="$(grep -o '<releaseNotes>[^<]*</releaseNotes>' <<<"$nuspec" || true)"

  if [ "$notes" != "<releaseNotes>$RELEASE_URL/$tag</releaseNotes>" ]; then
    echo "$id.$version.nupkg does not link to its release, its release notes are" \
      "\"$notes\"" >&2
    exit 1
  fi
done

echo "$tag: verified $(echo "$packed" | wc -l | tr -d ' ') packages in $directory"
