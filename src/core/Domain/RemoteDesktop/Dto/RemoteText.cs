namespace Domain.RemoteDesktop.Dto;

/// <summary>
/// Символы, набранные оператором на клавиатуре мобильного устройства.
/// </summary>
public class RemoteText
{
    public Guid SessionId { get; set; }

    public string Text { get; set; } = string.Empty;
}
