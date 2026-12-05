using API.Dto.Booking;

namespace API.Dto.Auth;

public record UserMeResponse(
    Guid Id,
    string Username,
    IReadOnlyList<GetBookingResponse> Bookings
);