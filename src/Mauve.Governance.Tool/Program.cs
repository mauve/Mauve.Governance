using Mauve.Governance.Tool;
using Mauve.Cli.Invocation;

return await CliInvoker.RunAsync<GovernanceCommand>(
    args,
    GovernanceCli.CreateHostOptions()).ConfigureAwait(false);
