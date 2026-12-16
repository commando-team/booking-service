namespace API.Dto.Resource;

public record GetResourceResponse(
    Guid Id,
    string Name,
    Guid OwnerId,
    IReadOnlyList<BookedTimeSlotResponse> BookedSlots,
    int WorkStartMinute = 0,
    int WorkEndMinute = 1440,
    bool AllowWeekends = true,
    int BufferMinutes = 0
);