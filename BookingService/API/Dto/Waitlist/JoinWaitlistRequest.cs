namespace API.Dto.Waitlist;

public record JoinWaitlistRequest(Guid ResourceId, DateTimeOffset From, DateTimeOffset To);