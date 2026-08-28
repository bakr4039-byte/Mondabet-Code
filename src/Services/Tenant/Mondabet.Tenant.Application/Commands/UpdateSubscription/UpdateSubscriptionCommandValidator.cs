using FluentValidation;

namespace Mondabet.Tenant.Application.Commands.UpdateSubscription;

/// <summary>
/// BUG FIX: no validation existed at all on subscription updates — a SuperAdmin could
/// (even by an honest UI mistake, not just maliciously) set EndDate in the past, which
/// would make the tenant look expired retroactively with no warning. This is a narrow,
/// safe validation fix — it does NOT address the separate, larger gap that no service
/// actually enforces subscription expiry yet (see PROJECT-STATUS.md).
/// </summary>
public class UpdateSubscriptionCommandValidator : AbstractValidator<UpdateSubscriptionCommand>
{
    public UpdateSubscriptionCommandValidator()
    {
        RuleFor(x => x.Dto.PackageId).NotEmpty();
        RuleFor(x => x.Dto.EndDate)
            .GreaterThan(DateTime.UtcNow)
            .WithMessage("Subscription end date must be in the future.");
    }
}
