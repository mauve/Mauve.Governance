# Mauve.Governance.Testing.Analyzers

This analyzer checks feature and requirement metadata on test methods during
compilation. It reports missing or invalid feature metadata, invalid or
cross-feature requirement IDs, duplicate metadata, and invalid validation
target IDs (`MGTEST001` through `MGTEST005`).

Add it to a test project and require that project to build in CI:

```xml
<PackageReference Include="Mauve.Governance.Testing.Analyzers"
                  Version="1.2.3"
                  PrivateAssets="all" />
```

Replace `1.2.3` with the analyzer version that matches the Governance release
you use. The analyzer targets `netstandard2.0`.

The repository's managed `.editorconfig` does not install this package or
build consumer projects. Without a required build gate, the analyzer does
not enforce metadata. See the
[test metadata guide](https://github.com/mauve/Mauve.Governance/blob/main/docs/testing-adapters.md).
