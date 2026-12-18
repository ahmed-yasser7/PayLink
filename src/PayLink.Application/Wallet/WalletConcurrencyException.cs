namespace PayLink.Application.Wallets;

public sealed class WalletConcurrencyException(string message, Exception inner) : Exception(message, inner);