namespace ShiftManager.Api.Models;

public class Employee
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;

    public ICollection<Shift> Shifts { get; set; } = new List<Shift>();
}