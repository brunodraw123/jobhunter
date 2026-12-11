using System;

namespace JobHunterApp.Models;

public class JobSearchQuery
{
    public int Id { get; set; }
    public string Platform { get; set; } = "LinkedIn";
    public string SearchUrl { get; set; } = "";
    public string QueryParams { get; set; } = "";
    public string Scope { get; set; } = "All"; // "National", "International", "All"
    public string TargetStack { get; set; } = "Auto";
    public string DatePosted { get; set; } = "all"; // "all", "past24h", "pastWeek", "pastMonth"
    public int ResultsFound { get; set; } = 0;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
