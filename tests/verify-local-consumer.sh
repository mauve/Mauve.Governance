#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"

for command in dotnet jq sha256sum; do
    if ! command -v "$command" >/dev/null 2>&1; then
        echo "Required command not found: $command" >&2
        exit 1
    fi
done

if [[ -z "${DOTNET_ROOT:-}" ]]; then
    DOTNET_ROOT="$(dirname "$(readlink -f "$(command -v dotnet)")")"
    export DOTNET_ROOT
fi

version="$(dotnet msbuild src/Mauve.Governance.Tool/Mauve.Governance.Tool.csproj \
    -getProperty:Version -nologo)"
if [[ ! "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo "Could not determine the current Governance package version: $version" >&2
    exit 1
fi
templates_version="$(dotnet msbuild src/Mauve.Governance.Tool/Mauve.Governance.Tool.csproj \
    -getProperty:GovernanceTemplatesVersion -nologo)"
if [[ ! "$templates_version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo "Could not determine the current Governance Templates package version: $templates_version" >&2
    exit 1
fi

work="$(mktemp -d)"
trap 'rm -rf -- "$work"' EXIT
cp "$root/global.json" "$work/global.json"

feed="$work/feed"
mkdir -p "$feed"

packages=(
    src/Mauve.Governance.Tool
    src/Mauve.Governance.Templates
    src/Mauve.Governance.TestResults
    src/Mauve.Governance.Traceability
    src/Mauve.Governance.Requirements
    src/Mauve.Governance.Testing
    src/Mauve.Governance.Testing.MSTest
    src/Mauve.Governance.Testing.Analyzers
    src/Mauve.Governance.Logging.Analyzers
    src/Mauve.Governance.Testing.TrxLogger
)
for project in "${packages[@]}"; do
    dotnet pack "$project" --configuration Release --output "$feed" --verbosity quiet \
        "-p:GovernanceVersion=$version" "-p:GovernanceTemplatesVersion=$templates_version"
done

cli_mapping=""
if [[ -n "${MAUVE_CLI_FEED:-}" ]]; then
    if [[ ! -d "$MAUVE_CLI_FEED" ]]; then
        echo "MAUVE_CLI_FEED is not a directory: $MAUVE_CLI_FEED" >&2
        exit 1
    fi
    shopt -s nullglob
    cli_packages=("$MAUVE_CLI_FEED"/Mauve.Cli*.nupkg)
    shopt -u nullglob
    if (( ${#cli_packages[@]} == 0 )); then
        echo "MAUVE_CLI_FEED contains no Mauve.Cli package." >&2
        exit 1
    fi
    cp "${cli_packages[@]}" "$feed/"
    cli_mapping='    <package pattern="Mauve.Cli*" />'
fi

cat > "$work/NuGet.Config" <<EOF
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="governance-local" value="$feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="governance-local">
      <package pattern="Mauve.Governance.*" />
$cli_mapping
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
EOF

export NUGET_PACKAGES="$work/packages"
export NUGET_HTTP_CACHE_PATH="$work/http-cache"
export DOTNET_CLI_HOME="$work/cli-home"

tool="$work/tool/governance"
dotnet tool install Mauve.Governance.Tool --version "$version" \
    --tool-path "$work/tool" --configfile "$work/NuGet.Config" --verbosity quiet

legacy="$work/legacy-consumer"
mkdir -p "$legacy/.mauve-governance"
jq '{SchemaVersion, BundleVersion, Files, Profile: "core", ToolVersion}' \
    "$root/src/Mauve.Governance.Templates/history/0.28.0.json" > "$legacy/.mauve-governance/manifest.json"
cat > "$legacy/.editorconfig" <<'EOF'
root = true

[*]
charset = utf-8
end_of_line = lf
insert_final_newline = true

[*.cs]
dotnet_diagnostic.MGTEST001.severity = error
dotnet_diagnostic.MGTEST002.severity = error
dotnet_diagnostic.MGTEST003.severity = error
dotnet_diagnostic.MGTEST004.severity = error
dotnet_diagnostic.MGLOG001.severity = error
dotnet_diagnostic.MGLOG002.severity = error
EOF
printf '\n[*.json]\nindent_size = 2\n' >> "$legacy/.editorconfig"
cat > "$legacy/.globalconfig" <<'EOF'
# Repository-owned analyzer additions. Governance updates preserve this file.
# Root and nested .editorconfig settings take precedence over global settings.
# Do not lower required MGTEST or MGLOG diagnostic severities.
is_global = true
EOF
legacy_before="$(sha256sum "$legacy/.editorconfig")"
mkdir -p "$legacy/.config" "$work/bin"
printf '{"version":1,"isRoot":true,"tools":{"mauve.governance.tool":{"version":"0.19.0","commands":["governance"]}}}\n' \
    > "$legacy/.config/dotnet-tools.json"
git -C "$legacy" init -q
git -C "$legacy" add .
git -C "$legacy" -c user.name=Fixture -c user.email=fixture@example.invalid commit -qm 'Schema-2 consumer'
cat > "$work/bin/gh" <<'MOCK'
#!/usr/bin/env bash
set -euo pipefail
case "$1 $2" in
    'release view') printf 'v%s\n' "$BOOTSTRAP_VERSION" ;;
    'api repos/mauve/Mauve.Governance/releases/tags/'*)
        jq -nc --arg tag "v$BOOTSTRAP_VERSION" --arg name "Mauve.Governance.Tool.$BOOTSTRAP_VERSION.nupkg" \
            --arg digest "sha256:$BOOTSTRAP_DIGEST" --argjson size "$BOOTSTRAP_SIZE" \
            '{tag_name:$tag,draft:false,prerelease:false,assets:[{name:$name,digest:$digest,size:$size,id:1}]}' ;;
    'api repos/mauve/Mauve.Governance/releases/assets/1') cat "$BOOTSTRAP_PACKAGE" ;;
    *) echo "Unexpected gh invocation: $*" >&2; exit 1 ;;
esac
MOCK
chmod +x "$work/bin/gh"
export BOOTSTRAP_VERSION="$version" BOOTSTRAP_PACKAGE="$feed/Mauve.Governance.Tool.$version.nupkg"
BOOTSTRAP_DIGEST="$(sha256sum "$BOOTSTRAP_PACKAGE" | cut -d ' ' -f1)"
BOOTSTRAP_SIZE="$(wc -c < "$BOOTSTRAP_PACKAGE")"
export BOOTSTRAP_DIGEST BOOTSTRAP_SIZE
awk '/^      - id: update$/ { update = 1 }
     update && /^        run: \|$/ { capture = 1; next }
     capture && /^      - / { exit }
     capture { sub(/^          /, ""); print }' \
    "$root/src/Mauve.Governance.Templates/templates/.github/workflows/governance-update.yml" > "$work/bootstrap.sh"
test -s "$work/bootstrap.sh"
if (
    cd "$legacy"
    PATH="$work/bin:$PATH" GITHUB_OUTPUT="$work/rejected-output" \
        BOOTSTRAP_DIGEST="$(printf '%064d' 0)" bash "$work/bootstrap.sh"
) > "$work/rejected-bootstrap.log" 2>&1; then
    echo 'Bootstrap accepted a package with the wrong digest.' >&2
    exit 1
fi
grep -q 'FAILED' "$work/rejected-bootstrap.log"
test -z "$(git -C "$legacy" status --porcelain)"
test ! -e "$work/rejected-output"
if "$tool" repo update "$legacy" --apply > "$work/collision.log" 2>&1; then
    echo 'Update accepted an unmanaged .globalconfig.' >&2
    exit 1
fi
grep -q "Unmanaged file at '.globalconfig'" "$work/collision.log"
rm "$legacy/.globalconfig"
(
    cd "$legacy"
    PATH="$work/bin:$PATH" GITHUB_OUTPUT="$work/bootstrap-output" bash "$work/bootstrap.sh"
)
grep -qx changed=true "$work/bootstrap-output"
git -C "$legacy" diff --cached --name-only > "$work/staged"
grep -qx '.mauve-governance/customizations/style-guide.md.base' "$work/staged"
grep -qx '.github/workflows/governance-update.yml' "$work/staged"
grep -qx '.globalconfig' "$work/staged"
if grep -qx '.mauve-governance/customizations/.editorconfig.base' "$work/staged"; then
    echo 'Consumer-owned .editorconfig was given a managed base.' >&2
    exit 1
fi
git -C "$legacy" -c user.name=Fixture -c user.email=fixture@example.invalid commit -qm 'Schema-3 migration'
GITHUB_OUTPUT="$work/noop-output" "$tool" repo upgrade "$legacy" --from-running-tool
grep -qx changed=false "$work/noop-output"
"$tool" repo validate "$legacy"
"$tool" repo update "$legacy" --check
test "$legacy_before" = "$(sha256sum "$legacy/.editorconfig")"
jq -e --arg version "$templates_version" \
    '.SchemaVersion == 3 and .BundleVersion == $version and
     (any(.Files[]; .Path == ".globalconfig" and .BasePath == null)) and
     (all(.Files[]; .Path != ".editorconfig"))' \
    "$legacy/.mauve-governance/manifest.json" >/dev/null
echo 'Verified actual workflow bootstrap and packaged schema-2 migration, managed analyzer baseline and consumer .editorconfig preservation.'

seed_consumer() {
    local profile="$1"
    local target_framework="$2"
    local consumer="$work/$profile-$target_framework"
    mkdir -p "$consumer/docs/Requirements/Planned" "$consumer/src"
    cat > "$consumer/docs/Requirements/README.md" <<'EOF'
# Requirement lifecycle

Features are documented here and proposals belong in `Planned/`.
EOF
    cat > "$consumer/docs/Requirements/Planned/README.md" <<'EOF'
# Planned requirements

Draft requirements are not active implementation or test evidence.
EOF
    cat > "$consumer/docs/Requirements/FEAT-Consumer-Smoke.md" <<'EOF'
# FEAT-Consumer: Local package consumer

## Status

**PARTIAL**. This synthetic consumer exercises local package installation.

## Capability

Verify the packages through a newly created MSTest project.

## Context

The fixture uses the packaged metadata analyzer, MSTest adapter and TRX logger.

## Requirements

### FEAT-Consumer-001 - Packaged metadata reaches the runner

The test declares its owning feature and requirement, and the runner TRX
preserves that metadata for evidence import.

**Acceptance:** a real MSTest run is imported with a passing observation.

**Security:** missing test metadata is rejected by an analyzer diagnostic.

## Metrics Impact

**Instruments:** none - no runtime instruments are added.

No runtime metrics are introduced by this consumer verification.

## Verification

`tests/verify-local-consumer.sh` creates and validates this disposable consumer.

## Diagrams

The package-to-test-runner path is linear; no placement diagram is needed.
EOF
    cat > "$consumer/docs/validation-gaps.md" <<'EOF'
# Validation gaps

| Requirement | Validation method | Evidence or procedure | Owner | Validation targets | Prerequisites | Gap or waiver details |
| --- | --- | --- | --- | --- | --- | --- |
| FEAT-Consumer-001 | portable automated | `src/ConsumerTests.cs` | Consumer smoke test |  | .NET 10/11 SDK | Executed locally by the consumer readiness script. |
EOF
    cat > "$consumer/src/ConsumerTests.cs" <<'EOF'
using Mauve.Governance.Testing.MSTest;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LocalConsumer;

[TestClass]
public sealed class ConsumerTests
{
    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-Consumer/FEAT-Consumer-001 Packaged metadata")]
    public void PackagedTestMetadataIsEmitted() =>
        Assert.IsNotNull(typeof(ConsumerTests).GetMethod(nameof(PackagedTestMetadataIsEmitted)));
}
EOF
    cat > "$consumer/Consumer.Tests.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>$target_framework</TargetFramework>
    <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>
    <IsPackable>false</IsPackable>
    <IsTestProject>true</IsTestProject>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <GovernanceVersion>$version</GovernanceVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="MSTest" Version="4.5.1" />
    <PackageReference Include="Mauve.Governance.Testing.MSTest" Version="\$(GovernanceVersion)" />
    <PackageReference Include="Mauve.Governance.Testing.Analyzers" Version="\$(GovernanceVersion)" />
    <PackageReference Include="Mauve.Governance.Logging.Analyzers" Version="\$(GovernanceVersion)" />
    <PackageReference Include="Mauve.Governance.Testing.TrxLogger" Version="\$(GovernanceVersion)" />
  </ItemGroup>
</Project>
EOF
}

for profile in core core-requirements; do
  for target_framework in net10.0 net11.0; do
    consumer="$work/$profile-$target_framework"
    seed_consumer "$profile" "$target_framework"

    if "$tool" repo init "$consumer" --profile "$profile" \
        --bundle-version "$templates_version" --check; then
        echo "Expected the first $profile init --check to report pending files." >&2
        exit 1
    else
        status=$?
        if (( status != 1 )); then
            echo "Unexpected init --check exit code for $profile: $status" >&2
            exit "$status"
        fi
    fi

    "$tool" repo init "$consumer" --profile "$profile" --bundle-version "$templates_version"
    "$tool" repo validate "$consumer"
    for managed_path in \
        ".github/instructions/governance-feature-documents.instructions.md" \
        ".github/instructions/governance-policy-extensions.instructions.md" \
        ".github/agents/governance-feature-author.agent.md"; do
        cmp "$root/src/Mauve.Governance.Templates/templates/$managed_path" "$consumer/$managed_path"
        managed_hash="$(sha256sum "$consumer/$managed_path" | cut -d ' ' -f 1)"
        jq -e --arg path "$managed_path" --arg hash "${managed_hash^^}" \
            '.Files | any(.Path == $path and .Sha256 == $hash)' \
            "$consumer/.mauve-governance/manifest.json" >/dev/null
    done

    project="$consumer/Consumer.Tests.csproj"
    (
        cd "$consumer"
        dotnet tool restore --configfile "$work/NuGet.Config" --verbosity quiet
        [[ "$(dotnet tool run governance -- --version)" == "$version" ]]
        [[ "$(dotnet tool run governance -- version --require '>=0.19.0,!0.0.0')" == "$version" ]]
        if dotnet tool run governance -- version --require "!$version"; then
            echo "Expected the Tool to reject its excluded version." >&2
            exit 1
        fi
        dotnet tool run governance -- repo validate .
        dotnet restore "$project" --configfile "$work/NuGet.Config" \
            --packages "$NUGET_PACKAGES" --verbosity quiet
        dotnet test "$project" --no-restore --logger governance-trx \
            --results-directory "$consumer/TestResults" --verbosity quiet
        cat > "$consumer/src/UnknownRequirement.cs" <<'EOF'
using Microsoft.VisualStudio.TestTools.UnitTesting;
[TestClass]
public sealed class UnknownRequirement
{
    [TestMethod]
    [TestProperty("Requirement", "FEAT-Consumer/FEAT-Consumer-999")]
    public void MissingRequirement() { }
}
EOF
        if unknown_output=$(dotnet build "$project" --no-restore --verbosity quiet 2>&1); then
            echo "Expected unknown requirement metadata to fail the consumer build." >&2
            exit 1
        fi
        if ! grep -q 'error MGTEST007:' <<<"$unknown_output"; then
            printf '%s\n' "$unknown_output" >&2
            echo "Expected the unknown-requirement diagnostic." >&2
            exit 1
        fi
        rm "$consumer/src/UnknownRequirement.cs"
        dotnet build "$project" --no-restore --verbosity quiet
        cp -p "$consumer/docs/Requirements/FEAT-Consumer-Smoke.md" "$work/feature-backup.md"
        rm "$consumer/docs/Requirements/FEAT-Consumer-Smoke.md"
        if missing_output=$(dotnet build "$project" --no-restore --verbosity quiet 2>&1); then
            echo "Expected removed requirement documents to invalidate an incremental build." >&2
            exit 1
        fi
        if ! grep -q 'error MGTEST007:' <<<"$missing_output"; then
            printf '%s\n' "$missing_output" >&2
            echo "Expected an unknown-requirement diagnostic after removing the feature document." >&2
            exit 1
        fi
        cp -p "$work/feature-backup.md" "$consumer/docs/Requirements/FEAT-Consumer-Smoke.md"
        dotnet build "$project" --no-restore --verbosity quiet
    )

    mapfile -t trx_files < <(find "$consumer/TestResults" -maxdepth 1 \
        -type f -name 'governance-*.trx' -print)
    if (( ${#trx_files[@]} != 1 )); then
        echo "Expected one metadata-bearing MSTest TRX for $profile/$target_framework; found ${#trx_files[@]}." >&2
        exit 1
    fi
    report="$consumer/test-evidence.json"
    "$tool" evidence test import "${trx_files[0]}" --root "$consumer" --validation-target portable --output "$report"
    jq -e '
        .Runs | length == 1
    ' "$report" >/dev/null
    jq -e '
        .Features | any(.Id == "FEAT-Consumer" and .Status == "Passed" and .Passed == 1)
    ' "$report" >/dev/null
    jq -e '
        .Requirements | any(.Id == "FEAT-Consumer-001" and .Status == "Passed" and .Passed == 1)
    ' "$report" >/dev/null
    "$tool" evidence matrix "$consumer" --automated "$report" --output "$consumer/matrix.json" --verify
    jq -e '
        .cells | any(.requirement == "FEAT-Consumer-001" and .validationTarget == "portable"
            and .status == "Passed" and .testCompleteness.completeness == "Complete")
    ' "$consumer/matrix.json" >/dev/null

    traceability="$consumer/traceability.json"
    "$tool" evidence source generate "$consumer" "$traceability"
    "$tool" evidence source diff "$traceability" "$traceability" > "$consumer/traceability-diff.md"
    grep -q 'No source test declaration changes.' "$consumer/traceability-diff.md"
    jq -e '
        [.features[].id] | index("FEAT-Consumer") != null
    ' "$traceability" >/dev/null
    jq -e '
        [.tests[].requirements[]] | index("FEAT-Consumer-001") != null
    ' "$traceability" >/dev/null

    cat > "$consumer/docs/Requirements/Consumer-Editable-Notes.md" <<'EOF'
# Consumer-owned content

This file must survive a no-op Governance update.
EOF
    printf 'Consumer-owned feature template\n' > "$consumer/docs/Requirements/FEATURE_TEMPLATE.md"
    printf '| dotnet11 | Custom runtime target | SDK |\n' >> "$consumer/docs/validation-targets.md"
    printf '\n# Consumer formatting addition\n[*.json]\nindent_size = 2\n' >> "$consumer/.editorconfig"
    printf '\n## Consumer style\n\nUse domain names consistently.\n' >> "$consumer/style-guide.md"
    "$tool" repo validate "$consumer"
    before="$(find "$consumer/docs/Requirements" -type f -print0 |
        sort -z | xargs -0 sha256sum; sha256sum "$consumer/docs/validation-gaps.md" "$consumer/docs/validation-targets.md" "$consumer/.editorconfig" "$consumer/style-guide.md" "$consumer/.globalconfig")"
    "$tool" repo update "$consumer" --check
    "$tool" repo update "$consumer" --apply
    after="$(find "$consumer/docs/Requirements" -type f -print0 |
        sort -z | xargs -0 sha256sum; sha256sum "$consumer/docs/validation-gaps.md" "$consumer/docs/validation-targets.md" "$consumer/.editorconfig" "$consumer/style-guide.md" "$consumer/.globalconfig")"
    if [[ "$before" != "$after" ]]; then
        echo "No-op $profile/$target_framework update modified consumer-owned requirement files." >&2
        diff -u <(printf '%s\n' "$before") <(printf '%s\n' "$after") || true
        exit 1
    fi

    echo "Verified $profile/$target_framework enrollment, validation, packaged MSTest/TRX evidence, generation and editable-file preservation."
  done
done

negative="$work/negative"
mkdir -p "$negative/src"
cp "$work/core-net10.0/.editorconfig" "$negative/.editorconfig"
cp "$work/core-net10.0/.globalconfig" "$negative/.globalconfig"
cat > "$negative/Negative.Tests.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>
    <IsPackable>false</IsPackable>
    <IsTestProject>true</IsTestProject>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="MSTest" Version="4.5.1" />
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <PackageReference Include="Mauve.Governance.Testing.Analyzers" Version="$version" />
    <PackageReference Include="Mauve.Governance.Logging.Analyzers" Version="$version" />
  </ItemGroup>
</Project>
EOF
cat > "$negative/src/NegativeTests.cs" <<'EOF'
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class NegativeTests
{
    [TestMethod]
    public void MissingMetadataIsRejected() =>
        Assert.IsNotNull(typeof(NegativeTests).GetMethod(nameof(MissingMetadataIsRejected)));

    public static void UnstructuredLogIsRejected(ILogger logger) =>
        logger.LogInformation($"Order received {Guid.NewGuid()}");
}
EOF
(
    cd "$negative"
    dotnet restore "$negative/Negative.Tests.csproj" --configfile "$work/NuGet.Config" \
        --packages "$NUGET_PACKAGES" --verbosity quiet
)
if output="$(cd "$negative" && dotnet build "$negative/Negative.Tests.csproj" --no-restore \
    --verbosity quiet 2>&1)"; then
    echo "Expected missing metadata and invalid logging diagnostics to fail the negative build." >&2
    exit 1
fi
printf '%s\n' "$output"
for diagnostic in MGTEST001 MGLOG001 MGLOG002; do
    if ! grep -q "error $diagnostic:" <<<"$output"; then
        echo "Expected negative smoke diagnostic not found: $diagnostic" >&2
        exit 1
    fi
done

echo "Verified negative analyzer enforcement for missing metadata and structured logging."
