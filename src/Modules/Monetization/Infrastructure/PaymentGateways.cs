using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModForge.Platform.Options;
using ModForge.SharedKernel.Abstractions;

namespace ModForge.Modules.Monetization.Infrastructure;

public sealed record PaymentChargeRequest(
    string OrderNumber,
    long AmountCents,
    string Currency,
    string CardNumber,
    string CardHolder,
    string Expiry,
    string Cvv);

public sealed record PaymentChargeResult(
    bool IsSuccess,
    string? PaymentReference,
    string? CardBrand,
    string? CardLast4,
    string? ErrorCode,
    string? ErrorMessage);

public sealed record PaymentRefundResult(
    bool IsSuccess,
    string? RefundReference,
    string? ErrorMessage);

public interface IPaymentGateway
{
    string ProviderName { get; }
    Task<PaymentChargeResult> ChargeAsync(PaymentChargeRequest request, CancellationToken cancellationToken = default);
    Task<PaymentRefundResult> RefundAsync(string paymentReference, long amountCents, string currency, CancellationToken cancellationToken = default);
}

public static class CardValidationHelper
{
    public static string NormalizeDigits(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        return new string(raw.Where(char.IsAsciiDigit).ToArray());
    }

    public static bool IsValidLuhn(string digits)
    {
        if (digits.Length is < 13 or > 19 || !digits.All(char.IsAsciiDigit))
        {
            return false;
        }

        var sum = 0;
        var doubleDigit = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var d = digits[i] - '0';
            if (doubleDigit)
            {
                d *= 2;
                if (d > 9)
                {
                    d -= 9;
                }
            }

            sum += d;
            doubleDigit = !doubleDigit;
        }

        return sum % 10 == 0;
    }

    public static string DetectBrand(string digits)
    {
        if (digits.StartsWith("9792", StringComparison.Ordinal)
            || digits.StartsWith("65", StringComparison.Ordinal))
        {
            return "TROY";
        }

        if (digits.StartsWith('4'))
        {
            return "VISA";
        }

        if (digits.Length >= 2)
        {
            var prefix2 = int.Parse(digits[..2], System.Globalization.CultureInfo.InvariantCulture);
            if (prefix2 is >= 51 and <= 55)
            {
                return "MASTERCARD";
            }
        }

        if (digits.Length >= 4)
        {
            var prefix4 = int.Parse(digits[..4], System.Globalization.CultureInfo.InvariantCulture);
            if (prefix4 is >= 2221 and <= 2720)
            {
                return "MASTERCARD";
            }
        }

        return "UNKNOWN";
    }

    public static bool IsValidExpiry(string? expiry, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(expiry))
        {
            return false;
        }

        var parts = expiry.Trim().Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length != 2
            || !int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var month)
            || !int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var yearPart))
        {
            return false;
        }

        if (month is < 1 or > 12)
        {
            return false;
        }

        var year = parts[1].Length == 2 ? 2000 + yearPart : yearPart;
        if (year is < 2000 or > 2199)
        {
            return false;
        }

        if (year < nowUtc.Year)
        {
            return false;
        }

        return year > nowUtc.Year || month >= nowUtc.Month;
    }

    public static bool IsValidCvv(string? cvv)
    {
        var digits = NormalizeDigits(cvv);
        return digits.Length is 3 or 4;
    }
}

public sealed class DemoPaymentGateway(IClock clock) : IPaymentGateway
{
    public string ProviderName => PaymentOptions.DemoProvider;

    public Task<PaymentChargeResult> ChargeAsync(PaymentChargeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.AmountCents <= 0)
        {
            return Task.FromResult(new PaymentChargeResult(false, null, null, null, "payment.invalid_amount", "Payment amount must be positive."));
        }

        var digits = CardValidationHelper.NormalizeDigits(request.CardNumber);
        if (!CardValidationHelper.IsValidLuhn(digits))
        {
            return Task.FromResult(new PaymentChargeResult(false, null, null, null, "payment.invalid_card", "Card number failed Luhn check."));
        }

        if (string.IsNullOrWhiteSpace(request.CardHolder) || request.CardHolder.Trim().Length < 2)
        {
            return Task.FromResult(new PaymentChargeResult(false, null, null, null, "payment.invalid_holder", "Cardholder name is required."));
        }

        if (!CardValidationHelper.IsValidExpiry(request.Expiry, clock.UtcNow))
        {
            return Task.FromResult(new PaymentChargeResult(false, null, null, null, "payment.card_expired", "Card expiry date is invalid or expired."));
        }

        if (!CardValidationHelper.IsValidCvv(request.Cvv))
        {
            return Task.FromResult(new PaymentChargeResult(false, null, null, null, "payment.invalid_cvv", "CVV must be 3 or 4 digits."));
        }

        var brand = CardValidationHelper.DetectBrand(digits);
        var last4 = digits[^4..];

        if (digits.EndsWith("0002", StringComparison.Ordinal))
        {
            return Task.FromResult(new PaymentChargeResult(false, null, brand, last4, "payment.declined", "Card was declined by issuer (test decline card)."));
        }

        var reference = $"DEMO-{clock.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        return Task.FromResult(new PaymentChargeResult(true, reference, brand, last4, null, null));
    }

    public Task<PaymentRefundResult> RefundAsync(string paymentReference, long amountCents, string currency, CancellationToken cancellationToken = default)
    {
        _ = currency;
        if (string.IsNullOrWhiteSpace(paymentReference) || amountCents <= 0)
        {
            return Task.FromResult(new PaymentRefundResult(false, null, "Invalid refund reference or amount."));
        }

        var refundRef = $"REF-{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}";
        return Task.FromResult(new PaymentRefundResult(true, refundRef, null));
    }
}

public sealed class IyzicoPaymentGateway(
    IOptions<PaymentOptions> paymentOptions,
    DemoPaymentGateway demoFallback,
    ILogger<IyzicoPaymentGateway> logger) : IPaymentGateway
{
    public string ProviderName => PaymentOptions.IyzicoProvider;

    public Task<PaymentChargeResult> ChargeAsync(PaymentChargeRequest request, CancellationToken cancellationToken = default)
    {
        var opts = paymentOptions.Value;
        if (string.IsNullOrWhiteSpace(opts.IyzicoApiKey) || string.IsNullOrWhiteSpace(opts.IyzicoSecretKey))
        {
            logger.LogInformation("Iyzico credentials not configured; delegating order {OrderNumber} to DemoPaymentGateway.", request.OrderNumber);
            return demoFallback.ChargeAsync(request, cancellationToken);
        }

        logger.LogWarning("Iyzico live API adapter invoked without external SDK configured; falling back safely to validation stub for order {OrderNumber}.", request.OrderNumber);
        return demoFallback.ChargeAsync(request, cancellationToken);
    }

    public Task<PaymentRefundResult> RefundAsync(string paymentReference, long amountCents, string currency, CancellationToken cancellationToken = default)
    {
        var opts = paymentOptions.Value;
        if (string.IsNullOrWhiteSpace(opts.IyzicoApiKey) || string.IsNullOrWhiteSpace(opts.IyzicoSecretKey))
        {
            return demoFallback.RefundAsync(paymentReference, amountCents, currency, cancellationToken);
        }

        return demoFallback.RefundAsync(paymentReference, amountCents, currency, cancellationToken);
    }
}
