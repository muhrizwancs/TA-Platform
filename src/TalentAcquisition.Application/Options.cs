namespace TalentAcquisition.Application;

public sealed class WorkflowOptions
{
    public int VideoMinSeconds { get; set; } = 30;
    public int VideoMaxSeconds { get; set; } = 60;
    /// <summary>Optional link to a separate LMS. Leave empty to use only the built-in learning portal.</summary>
    public string ExternalLmsUrl { get; set; } = string.Empty;
}
