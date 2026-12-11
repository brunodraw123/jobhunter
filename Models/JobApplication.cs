using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace JobHunterApp.Models;

[Table("JobApplications")]
public class JobApplication
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    [MaxLength(50)]
    public string Platform { get; set; } = "LinkedIn";

    [Required]
    [MaxLength(150)]
    public string ExternalJobId { get; set; } = string.Empty;

    [Required]
    [MaxLength(255)]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    [MaxLength(255)]
    public string Company { get; set; } = string.Empty;

    [MaxLength(150)]
    public string Location { get; set; } = "Remoto";

    [Required]
    [MaxLength(1000)]
    public string JobUrl { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string DetectedStack { get; set; } = "DotNet_Backend";

    [Required]
    [MaxLength(255)]
    public string ResumeUsed { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string Status { get; set; } = "Capturada";

    public bool IsSimulation { get; set; } = false;

    public string? Notes { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime? AppliedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
