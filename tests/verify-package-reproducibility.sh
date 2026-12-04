#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
commit="$(git -C "$root" rev-parse HEAD)"
repository="$(git -C "$root" remote get-url origin)"
mkdir -p "$root/artifacts/package-reproducibility"
evidence="$(mktemp -d "$root/artifacts/package-reproducibility/run.XXXXXXXX")"
work="$(mktemp -d "${TMPDIR:-/tmp}/governance-repro.XXXXXXXX")"
trap 'rm -rf -- "$work"' EXIT
version_args=()
if [[ $# -gt 1 ]]; then
    echo "Usage: $0 [version]" >&2
    exit 2
fi
if [[ $# -eq 1 ]]; then
    version_args+=("-p:Version=$1" "-p:PackageVersion=$1")
fi

for checkout in first second; do
    source="$work/$checkout/source"
    git clone --quiet --no-local --no-checkout "$root" "$source"
    git -C "$source" remote set-url origin "$repository"
    git -C "$source" checkout --quiet --detach "$commit"
    (
        cd "$source"
        export NUGET_PACKAGES="$work/$checkout/packages"
        export NUGET_HTTP_CACHE_PATH="$work/$checkout/http-cache"
        export DOTNET_CLI_HOME="$work/$checkout/home"
        dotnet restore Mauve.Governance.slnx --locked-mode
        dotnet pack Mauve.Governance.slnx -c Release --no-restore \
            --output "$work/$checkout/output" \
            "-p:SourceRevisionId=$commit" \
            -p:RepositoryBranch=refs/heads/main \
            -p:ContinuousIntegrationBuild=true \
            -p:DeterministicTimestamp=2000-01-01T00:00:00Z \
            "${version_args[@]}"
        cd "$work/$checkout/output"
        test "$(find . -maxdepth 1 -name '*.nupkg' | wc -l)" -eq 12
        test "$(find . -maxdepth 1 -name '*.snupkg' | wc -l)" -eq 12
        sha256sum ./*.nupkg ./*.snupkg | LC_ALL=C sort -k2 > "$evidence/$checkout.sha256"
    )
done

diff -u "$evidence/first.sha256" "$evidence/second.sha256"
printf 'Verified 12 packages and 12 symbol packages from independent checkouts and caches at %s.\n' "$commit"
printf 'Comparison evidence: %s\n' "$evidence"
