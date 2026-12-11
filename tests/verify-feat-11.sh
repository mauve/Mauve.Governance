#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"

pack_dir="$root/artifacts/feat-11"
rm -rf "$pack_dir"
mkdir -p "$pack_dir"

project_dir="$root/src/Mauve.Governance.Build"
dotnet pack "$project_dir/Mauve.Governance.Build.csproj" --configuration Release --output "$pack_dir" --nologo

dotnet test tests/Mauve.Governance.TestResults.Tests/Mauve.Governance.TestResults.Tests.csproj --nologo --filter ChangelogReleaseNotesTests

consumer_dir="$root/artifacts/feat-11/consumer"
rm -rf "$consumer_dir"
mkdir -p "$consumer_dir"
cat > "$consumer_dir/Consumer.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>
    <IsPackable>true</IsPackable>
    <PackageId>Consumer.ReleaseNotes.Smoke</PackageId>
    <Version>0.19.1</Version>
    <PackageReleaseNotes></PackageReleaseNotes>
    <PackageReadmeFile>README.md</PackageReadmeFile>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Mauve.Governance.Build" Version="0.19.0" />
  </ItemGroup>
</Project>
EOF
cat > "$consumer_dir/README.md" <<'EOF'
# Consumer smoke test
EOF
cat > "$consumer_dir/CHANGELOG.md" <<'EOF'
# Changelog

## [0.19.1] - 2026-12-12

### Fixed

- Fix the package metadata.

## [0.19.0] - 2026-12-11

### Added

- Add release notes support.
EOF

NUGET_PACKAGES="$root/artifacts/feat-11/nuget" dotnet restore "$consumer_dir/Consumer.csproj" --source "$pack_dir" --source https://api.nuget.org/v3/index.json --verbosity quiet
NUGET_PACKAGES="$root/artifacts/feat-11/nuget" dotnet pack "$consumer_dir/Consumer.csproj" --no-restore --configuration Release --output "$consumer_dir/output" --verbosity quiet

nupkg="$(find "$consumer_dir/output" -maxdepth 1 -name '*.nupkg' -print -quit)"
if [[ -z "$nupkg" ]]; then
  echo "Expected a generated package in $consumer_dir/output" >&2
  exit 1
fi
unzip -p "$nupkg" '*.nuspec' | grep -q "<releaseNotes>Fix the package metadata.\|Add release notes support." || {
  echo "Package release notes were not populated in the consumer pack." >&2
  exit 1
}

echo "Verified FEAT-11 build asset packaging and consumer pack-time release note generation."
