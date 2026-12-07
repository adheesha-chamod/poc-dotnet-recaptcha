using Microsoft.AspNetCore.Mvc;
using RecaptchaVerification.Api.Models;

namespace RecaptchaVerification.Api.Controllers;

/// <summary>
/// Creates a draft booking that holds seats. A flagged request still gets its booking,
/// but a shorter hold, so a bot can't keep seats away from customers for long.
/// </summary>
[ApiController]
[Route("v1/draft-bookings")]
public class DraftBookingsController(TimeProvider timeProvider) : ControllerBase
{
    public static readonly TimeSpan StandardHold = TimeSpan.FromMinutes(20);
    public static readonly TimeSpan FlaggedHold = TimeSpan.FromMinutes(5);

    [HttpPost]
    [RequireRecaptcha("create_booking")]
    public ActionResult<DraftBooking> Create(CreateDraftBookingRequest request)
    {
        var hold = HttpContext.GetRecaptchaResult()?.IsFlagged == true ? FlaggedHold : StandardHold;

        // Stubbed: a real system would hold the seats in the reservation system.
        var draft = new DraftBooking(
            $"DB-{Guid.NewGuid():N}"[..11].ToUpperInvariant(),
            request.OfferId,
            request.Passengers,
            timeProvider.GetUtcNow().Add(hold));

        return StatusCode(StatusCodes.Status201Created, draft);
    }
}
