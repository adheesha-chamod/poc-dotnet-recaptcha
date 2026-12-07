using System.ComponentModel.DataAnnotations;

namespace RecaptchaVerification.Api.Models;

public sealed record CreateDraftBookingRequest(
    [Required] string OfferId,
    [Range(1, 9)] int Passengers);

public sealed record DraftBooking(
    string Id,
    string OfferId,
    int Passengers,
    DateTimeOffset HoldExpiresAt);

public sealed record BookingLookupRequest(
    [Required, StringLength(6, MinimumLength = 6)] string BookingReference,
    [Required] string LastName);

public sealed record BookingSummary(
    string BookingReference,
    string LastName,
    string FlightNumber,
    DateOnly DepartureDate,
    string Status);
