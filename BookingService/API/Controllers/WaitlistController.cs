using API.Dto.Waitlist;
using API.Entities;
using API.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class WaitlistController(IWaitlistService waitlistService) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> JoinWaitlist([FromBody] JoinWaitlistRequest request)
    {
        var id = await waitlistService.JoinWaitlist(request.ResourceId, request.From, request.To);
        return CreatedAtRoute(nameof(GetWaitlistEntryById), new { id }, id);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<GetWaitlistEntryResponse>>> GetMyWaitlist()
    {
        var entries = await waitlistService.GetMyWaitlist();
        return Ok(entries.Select(MapToResponse).ToList());
    }

    [HttpGet("{id:guid}", Name = nameof(GetWaitlistEntryById))]
    public async Task<ActionResult<GetWaitlistEntryResponse>> GetWaitlistEntryById(Guid id)
    {
        var entry = await waitlistService.GetWaitlistEntry(id);
        return Ok(MapToResponse(entry));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> LeaveWaitlist(Guid id)
    {
        await waitlistService.LeaveWaitlist(id);
        return NoContent();
    }

    private static GetWaitlistEntryResponse MapToResponse(WaitlistEntry entry) =>
        new(
            entry.Id,
            entry.ResourceId,
            entry.UserId,
            entry.From,
            entry.To,
            entry.CreatedAt,
            entry.Status,
            entry.FulfilledBookingId
        );
}