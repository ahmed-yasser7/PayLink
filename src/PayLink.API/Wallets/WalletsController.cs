using Microsoft.AspNetCore.Mvc;

using PayLink.Application.Wallets;
using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

namespace PayLink.API.Wallets;

[ApiController]
[Route("api/wallets")]
public sealed class WalletsController(IWalletService wallets, IWalletRepository repository) : ControllerBase
{
    private const long SystemActorId = 0;

    // Opens a wallet for a customer or an agent.
    [HttpPost]
    public async Task<IActionResult> Create(CreateWalletRequest request)
    {
        var wallet = new Wallet
        {
            OwnerAccountId = request.OwnerUserId,
            OwnerType = request.IsAgent ? WalletOwnerType.Agent : WalletOwnerType.Customer
        };

        await repository.AddAsync(wallet);
        await repository.SaveChangesAsync();

        return CreatedAtAction(nameof(GetBalance), new { walletId = wallet.WalletId }, new { wallet.WalletId });
    }

    // FR-3: available and held balance.
    [HttpGet("{walletId:long}/balance")]
    public async Task<IActionResult> GetBalance(long walletId, CancellationToken ct)
    {
        var balance = await wallets.GetBalanceAsync(walletId, ct);

        if (balance is null)
            return NotFound();

        return Ok(new BalanceResponse(balance.WalletId, balance.Available.Amount, balance.Held.Amount));
    }

    // FR-3: transaction history (the ledger rows).
    [HttpGet("{walletId:long}/ledger")]
    public async Task<IActionResult> GetLedger(long walletId)
    {
        var wallet = await repository.GetAsync(walletId);

        if (wallet is null)
            return NotFound();

        var rows = wallet.Entries
            .OrderBy(e => e.CreatedAt)
            .Select(e => new LedgerRowResponse(
                e.EntryId, e.EntryType.ToString(), e.Direction.ToString(), e.Bucket.ToString(),
                e.Amount.Amount, e.BalanceAfter.Amount, e.ReferenceId, e.CreatedAt));

        return Ok(rows);
    }

    // FR-4: simulated card top-up. The same reference twice tops up once.
    [HttpPost("{walletId:long}/top-ups")]
    public async Task<IActionResult> TopUp(long walletId, TopUpRequest request, CancellationToken ct)
    {
        var result = await wallets.CreditAsync(
            new CreditRequest(walletId, Money.Egp(request.Amount), LedgerEntryType.TopUp,
                request.Reference, "top-up", SystemActorId), ct);

        var response = new OperationResponse(result.Status.ToString(), result.LedgerEntryIds);

        return result.Status switch
        {
            WalletOperationStatus.Succeeded or WalletOperationStatus.AlreadyApplied => Ok(response),
            WalletOperationStatus.WalletNotFound => NotFound(response),
            _ => BadRequest(response)
        };
    }
}

public sealed record CreateWalletRequest(long OwnerUserId, bool IsAgent = false);
public sealed record TopUpRequest(decimal Amount, string Reference);
public sealed record BalanceResponse(long WalletId, decimal Available, decimal Held);
public sealed record LedgerRowResponse(long EntryId, string EntryType, string Direction, string Bucket,
    decimal Amount, decimal BalanceAfter, string Reference, DateTimeOffset CreatedAt);
public sealed record OperationResponse(string Status, IReadOnlyList<long> LedgerEntryIds);