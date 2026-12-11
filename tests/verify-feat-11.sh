#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"

if (( $# > 1 )); then
    echo "Usage: $0 [new-output-directory]" >&2
    exit 2
fi
if (( $# == 1 )); then
    if [[ -e "$1" ]]; then
        echo "Output already exists: $1" >&2
        exit 1
    fi
    mkdir -p "$1"
    work="$(cd "$1" && pwd)"
else
    mkdir -p artifacts
    work="$(mktemp -d "$root/artifacts/feat-11.XXXXXXXX")"
fi

pack_dir="$work/feed"
consumer="$work/consumer"
mkdir -p "$pack_dir" "$consumer"
dotnet pack src/Mauve.Governance.Build/Mauve.Governance.Build.csproj -c Release -o "$pack_dir" \
    -p:Version=0.19.0 --nologo
dotnet test tests/Mauve.Governance.TestResults.Tests/Mauve.Governance.TestResults.Tests.csproj --nologo \
    --filter 'FullyQualifiedName~ChangelogReleaseNotesTests|FullyQualifiedName~VersionValueTests'
dotnet build src/Mauve.Governance.TestResults/Mauve.Governance.TestResults.csproj -c Release --no-restore --nologo
dotnet pack src/Mauve.Governance.TestResults/Mauve.Governance.TestResults.csproj -c Release \
    --no-build --no-restore -o "$work/repository-pack" --nologo

# Stop repository-wide MSBuild imports and preserve the repository's SDK pin.
printf '<Project />\n' > "$consumer/Directory.Build.props"
printf '<Project />\n' > "$consumer/Directory.Build.targets"
cp "$root/global.json" "$consumer/global.json"
cat > "$consumer/Consumer.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <IsPackable>true</IsPackable>
    <PackageId>Consumer.ReleaseNotes.Smoke</PackageId>
    <Version>0.19.1</Version>
    <Authors>Smoke test</Authors>
    <Description>Release notes consumer test.</Description>
    <PackageReadmeFile>README.md</PackageReadmeFile>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Mauve.Governance.Build" Version="0.19.0" />
    <None Include="README.md" Pack="true" PackagePath="/" />
  </ItemGroup>
</Project>
EOF
printf '# Consumer smoke test\n' > "$consumer/README.md"
cat > "$consumer/CHANGELOG.md" <<'EOF'
# Changelog

## [0.19.1] - 2026-12-12

### Fixed

- Current notes.

## [0.19.0] - 2026-12-11

### Added

- Previous notes.
EOF
cat > "$consumer/alternate.md" <<'EOF'
## [0.19.1] - 2026-12-12

- Alternate notes.
EOF
export NUGET_PACKAGES="$work/nuget"
dotnet restore "$consumer/Consumer.csproj" --source "$pack_dir" --verbosity quiet

pack() {
    local scenario="$1"
    shift
    dotnet pack "$consumer/Consumer.csproj" --no-restore -c Release -o "$work/$scenario" --verbosity quiet "$@"
}
notes() {
    unzip -p "$work/$1/Consumer.ReleaseNotes.Smoke.0.19.1.nupkg" '*.nuspec'
}

pack default
notes default | grep -q 'Current notes'
notes default | grep -q 'Previous notes'
pack override "-p:MauveGovernanceChangelogPath=$consumer/alternate.md" -p:MauveGovernanceReleaseNotesCount=1
notes override | grep -q 'Alternate notes'
if notes override | grep -q 'Previous notes'; then
    echo "Path override included default changelog notes." >&2
    exit 1
fi
pack disabled -p:MauveGovernanceReleaseNotesEnabled=false
if notes disabled | grep -q '<releaseNotes'; then
    echo "Disabled consumer package should not set release notes." >&2
    exit 1
fi
pack explicit -p:PackageReleaseNotes=ExplicitNotes
notes explicit | grep -q 'ExplicitNotes'

printf '## [0.19.1] - 2026-12-12\n' > "$consumer/empty.md"
for scenario in missing empty; do
    if pack "$scenario" "-p:MauveGovernanceChangelogPath=$consumer/$scenario.md" > "$work/$scenario.log" 2>&1; then
        echo "Expected $scenario changelog pack to fail." >&2
        exit 1
    fi
done
grep -q 'CHANGELOG.md was not found' "$work/missing.log"
grep -q 'is empty' "$work/empty.log"

echo "Verified FEAT-11 isolated consumer packing and failure paths in $work."
