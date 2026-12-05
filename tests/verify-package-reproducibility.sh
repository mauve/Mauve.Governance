#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
commit="$(git -C "$root" rev-parse HEAD)"
repository="$(git -C "$root" remote get-url origin)"
mkdir -p "$root/artifacts/package-reproducibility"
evidence="$(mktemp -d "$root/artifacts/package-reproducibility/run.XXXXXXXX")"
work="$(mktemp -d "${TMPDIR:-/tmp}/governance-repro.XXXXXXXX")"
trap 'rm -rf -- "$work"' EXIT
if [[ $# -gt 2 ]]; then
    echo "Usage: $0 [tool-version [templates-version]]" >&2
    exit 2
fi
tool_version="$(dotnet msbuild "$root/src/Mauve.Governance.Tool/Mauve.Governance.Tool.csproj" \
    -getProperty:Version -nologo)"
governance_version="$(dotnet msbuild "$root/src/Mauve.Governance.Tool/Mauve.Governance.Tool.csproj" \
    -getProperty:GovernanceVersion -nologo)"
if [[ $# -ge 1 ]]; then
    tool_version="$1"
    governance_version="$1"
fi
templates_version="$(dotnet msbuild "$root/src/Mauve.Governance.Tool/Mauve.Governance.Tool.csproj" \
    -getProperty:GovernanceTemplatesVersion -nologo)"
if [[ $# -eq 2 ]]; then
    templates_version="$2"
fi
package_version_args=("-p:Version=$tool_version" "-p:GovernanceVersion=$governance_version" \
    "-p:GovernanceTemplatesVersion=$templates_version")
restore_source_args=()
if [[ -n "${MAUVE_CLI_FEED:-}" ]]; then
    if [[ ! -d "$MAUVE_CLI_FEED" ]]; then
        echo "MAUVE_CLI_FEED is not a directory: $MAUVE_CLI_FEED" >&2
        exit 1
    fi
    restore_source_args=(--source "$MAUVE_CLI_FEED" --source https://api.nuget.org/v3/index.json)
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
        dotnet restore Mauve.Governance.slnx --locked-mode "${package_version_args[@]}" "${restore_source_args[@]}"
        dotnet pack Mauve.Governance.slnx -c Release --no-restore \
            --output "$work/$checkout/output" \
            "-p:SourceRevisionId=$commit" \
            -p:RepositoryBranch=refs/heads/main \
            -p:ContinuousIntegrationBuild=true \
            -p:DeterministicTimestamp=2000-01-01T00:00:00Z \
            "${package_version_args[@]}"
        cd "$work/$checkout/output"
        test "$(find . -maxdepth 1 -name '*.nupkg' ! -name '*.snupkg' | wc -l)" -eq 13
        test "$(find . -maxdepth 1 -name '*.snupkg' | wc -l)" -eq 13
        sha256sum ./*.nupkg ./*.snupkg | LC_ALL=C sort -k2 > "$evidence/$checkout.sha256"
    )
done

diff -u "$evidence/first.sha256" "$evidence/second.sha256"
printf 'Verified 13 packages and 13 symbol packages from independent checkouts and caches at %s.\n' "$commit"
printf 'Comparison evidence: %s\n' "$evidence"
