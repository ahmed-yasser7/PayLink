using Microsoft.AspNetCore.Mvc;

using PayLink.Application.Accounts;

namespace PayLink.API.Customers;

[ApiController]
[Route("api/customers")]
public sealed class CustomersController(ICustomerRegistrationService registration, IAccountRepository accounts)
    : ControllerBase
{
    /// <summary>FR-1 / US-01: registers a customer with Basic verification and opens their wallet.</summary>
    [HttpPost]
    [ProducesResponseType<RegisterCustomerResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterCustomerRequest request, CancellationToken ct)
    {
        var result = await registration.RegisterAsync(
            new RegisterCustomerCommand(request.FullName, request.Phone, request.Email), ct);

        return result.Status switch
        {
            RegistrationStatus.Registered => CreatedAtAction(
                nameof(Get),
                new { userId = result.UserId },
                new RegisterCustomerResponse(result.UserId!.Value, result.WalletId!.Value,
                    result.VerificationLevel!.Value.ToString())),
            RegistrationStatus.PhoneTaken => Conflict(new { error = result.Error }),
            _ => BadRequest(new { error = result.Error })
        };
    }

    [HttpGet("{userId:long}")]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(long userId, CancellationToken ct)
    {
        var account = await accounts.GetAsync(userId, ct);

        if (account?.CustomerProfile is null)
            return NotFound();

        return Ok(new CustomerResponse(
            account.UserId, account.FullName, account.Phone, account.Email,
            account.Status.ToString(), account.CustomerProfile.VerificationLevel.ToString(), account.CreatedAt));
    }
}

/// <param name="Phone">Egyptian mobile number, e.g. 01012345678 or +201012345678.</param>
public sealed record RegisterCustomerRequest(string FullName, string Phone, string? Email = null);

public sealed record RegisterCustomerResponse(long UserId, long WalletId, string VerificationLevel);

public sealed record CustomerResponse(long UserId, string FullName, string Phone, string? Email,
    string Status, string VerificationLevel, DateTimeOffset CreatedAt);