using Microsoft.AspNetCore.Mvc;
using RecaptchaVerification.Api.Models;

namespace RecaptchaVerification.Api.Controllers;

/// <summary>Flight search. A low score is only flagged, because blocking search loses real customers.</summary>
[ApiController]
[Route("v1/offers")]
public class OffersController : ControllerBase
{
    [HttpGet]
    [RequireRecaptcha("flight_search")]
    public ActionResult<IReadOnlyList<Offer>> Search([FromQuery] OfferSearchRequest search)
    {
        // Stubbed: a real system would ask the reservation system for availability.
        var date = search.DepartureDate!.Value;
        var origin = search.Origin.ToUpperInvariant();
        var destination = search.Destination.ToUpperInvariant();

        return new[]
        {
            new Offer("OF-1", "XX101", origin, destination, date, 120.00m, "USD"),
            new Offer("OF-2", "XX105", origin, destination, date, 95.50m, "USD"),
        };
    }
}
