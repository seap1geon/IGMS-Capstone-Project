using System.ComponentModel.DataAnnotations;

namespace IGMS.Application.DTOs;

public sealed record FarmAssistantQuestion(int ParcelId, long? AlertId, [StringLength(160)] string? Question);
public sealed record FarmAssistantParcel(int Id, string Name);
public sealed record FarmAssistantReply(int ParcelId, string ParcelName, string Mode, IReadOnlyList<string> Evidence);
public sealed record FarmAssistantChatReply(
    int ParcelId, string ParcelName, string Mode, string Message, IReadOnlyList<string> Evidence, string? NextCheck);
