using Microsoft.AspNetCore.Identity;

namespace SchoolMS.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public ApplicationUser() => Id = Guid.CreateVersion7();

    public Guid SchoolId { get; set; }
    public string FullName { get; set; } = "";
    public bool IsActive { get; set; } = true;
    /// <summary>Linked staff record (teachers).</summary>
    public Guid? StaffId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ApplicationRole : IdentityRole<Guid>
{
    public ApplicationRole() => Id = Guid.CreateVersion7();
    public ApplicationRole(string name) : this() => Name = name;
}
