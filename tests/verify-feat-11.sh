#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."

dotnet build src/Mauve.Governance.Build/Mauve.Governance.Build.csproj --nologo
dotnet test tests/Mauve.Governance.TestResults.Tests/Mauve.Governance.TestResults.Tests.csproj --nologo --filter ChangelogReleaseNotesTests
