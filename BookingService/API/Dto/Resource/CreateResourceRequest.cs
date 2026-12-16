namespace API.Dto.Resource;

public record CreateResourceRequest(
    string Name,
    int WorkStartMinute = 0,
    int WorkEndMinute = 1440,
    bool AllowWeekends = true,
    int BufferMinutes = 0
);