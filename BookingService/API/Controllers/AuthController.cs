using API.Dto.Auth;
using API.Dto.Booking;
using API.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(
    IAuthService authService,
    IBookingService bookingService,
    ICurrentUserService currentUserService
) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<AuthResponse>> Authenticate([FromBody] AuthRequest request)
    {
        var token = await authService.Authenticate(request.Username, request.Password);
        return Ok(new AuthResponse(token));
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<UserMeResponse>> GetMe()
    {
        var userId = currentUserService.UserId;
        var user = await authService.GetUserById(userId);
        var bookings = await bookingService.GetUserBookings(userId);

        var bookingDtos = bookings
            .Select(b => new GetBookingResponse(
                b.Id,
                b.ResourceId,
                b.UserId,
                b.From,
                b.To,
                b.Status,
                b.Confirmed))
            .ToList();

        return Ok(new UserMeResponse(user.Id, user.Username, bookingDtos));
    }
}