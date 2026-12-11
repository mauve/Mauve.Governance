# Repository agent instructions

This editable file starts from a Mauve.Governance template and is linked from
the managed `AGENTS.md`. It is not manifest-owned: updates never replace it.
Record repository-specific rules for contributors and agents here, such as
required ADRs, test conventions, build commands and local policies. The
[Mauve.Governance Policy](../governance.md) still applies and a rule documented
here is not enforced until its own validator or required gate exists.

Always build and run Governance from this checkout, not a packaged local tool.
Before proposing feature-document changes, run
`dotnet run --project src/Mauve.Governance.Tool -f net11.0 -- repo validate .`
to check managed assets and supported requirement declarations using the
source-built Tool. This structural validation does not prove that tests ran or
that feature prose matches production behavior.

See the [contributor documentation](contributing/README.md) for framework
development and release procedures.
