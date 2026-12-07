using Microsoft.AspNetCore.Mvc;
using RecaptchaVerification.Api.Models;

namespace RecaptchaVerification.Api.Controllers;

/// <summary>
/// Finds a booking by reference and last name. Bots use this to guess references and harvest
/// personal data, so low scores are blocked and the check fails closed.
/// POST keeps the last name out of URLs and access logs.
/// </summary>
[ApiController]
[Route("v1/booking-lookups")]
public class BookingLookupsController : ControllerBase
{
    [HttpPost]
    [RequireRecaptcha("retrieve_booking")]
    public ActionResult<BookingSummary> Lookup(BookingLookupRequest request)
    {
        // Stubbed: a real system would look the booking up in the reservation system.
        return new BookingSummary(
            request.BookingReference.ToUpperInvariant(),
            request.LastName,
            "XX101",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14)),
            "Confirmed");
    }
}
