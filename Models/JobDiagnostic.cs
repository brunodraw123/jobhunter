using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace JobHunterApp.Models;

public class JobDiagnostic
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int? JobApplicationId { get; set; }

    [Required]
    [MaxLength(255)]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    [MaxLength(255)]
    public string Company { get; set; } = string.Empty;

    public int StepNumber { get; set; }

    [Required]
    [MaxLength(500)]
    public string IssueDetected { get; set; } = string.Empty;

    public string? AiDiagnosis { get; set; }

    public string? AiActionsExecuted { get; set; }

    public bool Resolved { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
