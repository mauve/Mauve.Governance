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

- Current notes. `A & B < C > D "quotes" 'apostrophe' % = ;`
- CDATA terminator: `]]>`

## [0.19.0] - 2026-12-11

### Added

- Previous notes.
EOF
cat > "$consumer/custom.nuspec" <<'EOF'
<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2010/07/nuspec.xsd">
  <metadata>
    <id>Consumer.ReleaseNotes.Smoke</id>
    <version>0.19.1</version>
    <authors>Smoke test</authors>
    <description>Release notes consumer test.</description>
    <releaseNotes><![CDATA[$MauveGovernanceNuspecReleaseNotes$]]></releaseNotes>
    <tags>$tags$</tags>
  </metadata>
</package>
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
python3 - "$work/default/Consumer.ReleaseNotes.Smoke.0.19.1.nupkg" <<'PY'
import sys
import zipfile
import xml.etree.ElementTree as ET

with zipfile.ZipFile(sys.argv[1]) as archive:
    root = ET.fromstring(archive.read(next(n for n in archive.namelist() if n.endswith(".nuspec"))))
notes = root.find(".//{*}releaseNotes")
expected = '### Fixed\n\n- Current notes. `A & B < C > D "quotes" \'apostrophe\' % = ;`\n- CDATA terminator: `]]>`\n\n### Added\n\n- Previous notes.'
if notes is None or notes.text != expected:
    raise SystemExit("SDK-generated nuspec did not preserve the raw release notes.")
PY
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

multi_consumer="$work/multi-consumer"
mkdir -p "$multi_consumer"
printf '<Project />\n' > "$multi_consumer/Directory.Build.props"
printf '<Project />\n' > "$multi_consumer/Directory.Build.targets"
cp "$root/global.json" "$multi_consumer/global.json"
cp "$consumer/CHANGELOG.md" "$multi_consumer/CHANGELOG.md"
cat > "$multi_consumer/Consumer.MultiTargeted.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFrameworks>net10.0;net11.0</TargetFrameworks>
    <IsPackable>true</IsPackable>
    <PackageId>Consumer.MultiTargeted.ReleaseNotes.Smoke</PackageId>
    <Version>0.19.1</Version>
    <Authors>Smoke test</Authors>
    <Description>Multi-targeted release notes consumer test.</Description>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Mauve.Governance.Build" Version="0.19.0" />
  </ItemGroup>
</Project>
EOF
dotnet restore "$multi_consumer/Consumer.MultiTargeted.csproj" \
    --source "$pack_dir" --source https://api.nuget.org/v3/index.json --verbosity quiet
dotnet pack "$multi_consumer/Consumer.MultiTargeted.csproj" --no-restore -c Release \
    -o "$work/multi-targeted" --verbosity quiet
python3 - "$work/multi-targeted/Consumer.MultiTargeted.ReleaseNotes.Smoke.0.19.1.nupkg" <<'PY'
import sys
import zipfile
import xml.etree.ElementTree as ET

with zipfile.ZipFile(sys.argv[1]) as archive:
    nuspec_name = next(name for name in archive.namelist() if name.endswith(".nuspec"))
    root = ET.fromstring(archive.read(nuspec_name))
notes = root.find(".//{*}releaseNotes")
if notes is None or "Current notes" not in (notes.text or ""):
    raise SystemExit("Multi-targeted package did not include changelog release notes.")
PY

dotnet msbuild "$consumer/Consumer.csproj" -t:_GetOutputItemsFromPack \
    "-p:NuspecFile=$consumer/custom.nuspec" \
    '-p:NuspecProperties=tags=CustomTag' -getProperty:NuspecProperties --verbosity quiet > "$work/early-properties.txt"
grep -q 'tags=CustomTag' "$work/early-properties.txt"
grep -q 'MauveGovernanceNuspecReleaseNotes=' "$work/early-properties.txt"
grep -q 'Current notes' "$work/early-properties.txt"
dotnet msbuild "$consumer/Consumer.csproj" -t:_GetOutputItemsFromPack \
    "-p:NuspecFile=$consumer/custom.nuspec" -p:MauveGovernanceReleaseNotesEnabled=false \
    '-p:NuspecProperties=tags=CustomTag' -getProperty:NuspecProperties --verbosity quiet > "$work/early-disabled.txt"
if grep -q 'MauveGovernanceNuspecReleaseNotes=' "$work/early-disabled.txt"; then
    echo "Disabled custom nuspec should not add release notes." >&2
    exit 1
fi
pack custom "-p:NuspecFile=$consumer/custom.nuspec" '-p:NuspecProperties=tags=CustomTag'
python3 - "$work/custom/Consumer.ReleaseNotes.Smoke.0.19.1.nupkg" <<'PY'
import sys
import zipfile
import xml.etree.ElementTree as ET

nupkg = sys.argv[1]
expected = '### Fixed\n\n- Current notes. `A & B < C > D "quotes" \'apostrophe\' % = ;`\n- CDATA terminator: `]]>`\n\n### Added\n\n- Previous notes.'
with zipfile.ZipFile(nupkg) as archive:
    nuspec_name = next(name for name in archive.namelist() if name.endswith(".nuspec"))
    root = ET.fromstring(archive.read(nuspec_name))

metadata = root.find(".//{*}metadata")
release_notes = metadata.find("{*}releaseNotes")
tags = metadata.find("{*}tags")
if release_notes is None or release_notes.text != expected:
    raise SystemExit(f"Custom nuspec release notes did not match: {release_notes.text!r}")
if tags is None or tags.text != "CustomTag":
    raise SystemExit("Custom nuspec NuspecProperties key was not preserved.")
PY

pack custom-explicit "-p:NuspecFile=$consumer/custom.nuspec" \
    "-p:MauveGovernanceChangelogPath=$consumer/missing.md" \
    '-p:PackageReleaseNotes=A & B < C > D "quotes" '\''apostrophe'\'' % = %3B' \
    '-p:NuspecProperties=tags=CustomTag'
python3 - "$work/custom-explicit/Consumer.ReleaseNotes.Smoke.0.19.1.nupkg" <<'PY'
import sys
import zipfile
import xml.etree.ElementTree as ET

nupkg = sys.argv[1]
expected = 'A & B < C > D quotes \'apostrophe\' % = ;'
with zipfile.ZipFile(nupkg) as archive:
    nuspec_name = next(name for name in archive.namelist() if name.endswith(".nuspec"))
    root = ET.fromstring(archive.read(nuspec_name))

metadata = root.find(".//{*}metadata")
release_notes = metadata.find("{*}releaseNotes")
if release_notes is None or release_notes.text is None or release_notes.text != expected:
    raise SystemExit("Custom nuspec explicit release notes did not preserve punctuation.")
PY

dotnet msbuild "$consumer/Consumer.csproj" -t:_GetOutputItemsFromPack \
    "-p:NuspecFile=$consumer/custom.nuspec" \
    "-p:MauveGovernanceChangelogPath=$consumer/missing.md" \
    '-p:PackageReleaseNotes=   ' '-p:NuspecProperties=tags=CustomTag' \
    -getProperty:PackageReleaseNotes,MauveGovernanceNuspecReleaseNotes,NuspecProperties --verbosity quiet \
    > "$work/whitespace-properties.json"
python3 - "$work/whitespace-properties.json" <<'PY'
import json
import sys

with open(sys.argv[1], encoding="utf-8") as file:
    properties = json.load(file)["Properties"]
if (properties["PackageReleaseNotes"] != "   " or
        properties["MauveGovernanceNuspecReleaseNotes"] != "   " or
        "MauveGovernanceNuspecReleaseNotes=   " not in properties["NuspecProperties"]):
    raise SystemExit("Whitespace-only explicit release notes were not preserved.")
PY
pack custom-whitespace "-p:NuspecFile=$consumer/custom.nuspec" \
    "-p:MauveGovernanceChangelogPath=$consumer/missing.md" \
    '-p:PackageReleaseNotes=   ' '-p:NuspecProperties=tags=CustomTag'

pack custom-no-properties "-p:NuspecFile=$consumer/custom.nuspec"
notes custom-no-properties | grep -q 'CDATA terminator:'

printf '## [0.19.1] - 2026-12-12\n' > "$consumer/empty.md"
for scenario in missing empty; do
    if pack "$scenario" "-p:MauveGovernanceChangelogPath=$consumer/$scenario.md" > "$work/$scenario.log" 2>&1; then
        echo "Expected $scenario changelog pack to fail." >&2
        exit 1
    fi
    if dotnet msbuild "$consumer/Consumer.csproj" -t:_GetOutputItemsFromPack \
        "-p:NuspecFile=$consumer/custom.nuspec" \
        "-p:MauveGovernanceChangelogPath=$consumer/$scenario.md" > "$work/early-$scenario.log" 2>&1; then
        echo "Expected early custom nuspec read with $scenario changelog to fail." >&2
        exit 1
    fi
done
grep -q 'CHANGELOG.md was not found' "$work/missing.log"
grep -q 'is empty' "$work/empty.log"

echo "Verified FEAT-11 isolated consumer packing and failure paths in $work."
