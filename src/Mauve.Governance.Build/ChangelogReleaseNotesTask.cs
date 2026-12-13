using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Mauve.Governance.Build;

public sealed class ChangelogReleaseNotesTask : Microsoft.Build.Utilities.Task
{
    [Required]
    public string ChangelogFile { get; set; } = string.Empty;

    [Required]
    public string PackageVersion { get; set; } = string.Empty;

    public int ReleaseCount { get; set; } = -1;

    [Output]
    public string ReleaseNotes { get; set; } = string.Empty;

    [Output]
    public string NuspecReleaseNotes { get; set; } = string.Empty;

    public override bool Execute()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(ReleaseNotes))
            {
                ReleaseNotes = ChangelogReleaseNotes.ExtractReleaseNotes(ChangelogFile, PackageVersion, ReleaseCount);
            }

            NuspecReleaseNotes = ReleaseNotes.Replace("]]>", "]]]]><![CDATA[>", StringComparison.Ordinal);
            return true;
        }
        catch (Exception exception)
        {
            Log.LogErrorFromException(exception, true, true, ChangelogFile);
            return false;
        }
    }
}
