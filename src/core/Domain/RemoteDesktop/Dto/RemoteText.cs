using MessagePack;

namespace Domain.RemoteDesktop.Dto;

/// <summary>
/// Символы, набранные оператором на клавиатуре мобильного устройства.
/// </summary>
[MessagePackObject]
public class RemoteText
{
    [Key("sessionId")]
    public Guid SessionId { get; set; }

    [Key("text")]
    public string Text { get; set; } = string.Empty;
}
