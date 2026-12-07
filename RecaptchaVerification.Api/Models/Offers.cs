using System.ComponentModel.DataAnnotations;

namespace RecaptchaVerification.Api.Models;

public sealed record OfferSearchRequest(
    [Required, StringLength(3, MinimumLength = 3)] string Origin,
    [Required, StringLength(3, MinimumLength = 3)] string Destination,
    [Required] DateOnly? DepartureDate);

public sealed record Offer(
    string Id,
    string FlightNumber,
    string Origin,
    string Destination,
    DateOnly DepartureDate,
    decimal Fare,
    string Currency);
