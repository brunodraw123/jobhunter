using System;

namespace JobHunterApp.Models;

public class JobAuditLog
{
    public int Id { get; set; }
    public string JobTitle { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string? Location { get; set; }
    public string? JobUrl { get; set; }
    public string Platform { get; set; } = "LinkedIn";
    public string Decision { get; set; } = "Descartada"; // "Aprovada", "Descartada", "Já no Banco"
    public string RejectionReason { get; set; } = string.Empty;
    public string? MatchDetails { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

