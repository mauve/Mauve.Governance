# MSTest metadata example

This project is a small MSTest fixture. It shows the native MSTest properties
that connect one test method to a feature and requirement. It is also used by
the repository's evidence-collection workflow.

The fixture does **not** install the Governance Tool, analyzers, or TRX
logger. It is not a complete consumer setup or proof that a hosted consumer
workflow ran.

## Run the test

From the repository root, run:

```sh
dotnet test examples/Mauve.Governance.MSTest.Example
```

The test declares `FEAT-01` and `FEAT-01-001` in
[`Test1.cs`](Test1.cs). These annotations identify the test's declared
coverage. They do not prove that the test passed.

## Continue to a consumer workflow

For repository enrollment, see the [bootstrap guide](../../docs/bootstrap.md).
For adapters, analyzers, metadata-bearing TRX and evidence import, see the
[test metadata guide](../../docs/testing-adapters.md). Framework contributors
can run the isolated local-package consumer check in the
[local consumer procedure](../../docs/contributing/local-consumer.md).
