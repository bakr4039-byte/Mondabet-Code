using MediatR;
using Mondabet.Identity.Application.DTOs;
using Mondabet.Identity.Application.Interfaces;
using Mondabet.Shared.Domain;

namespace Mondabet.Identity.Application.Commands.Login;

public class LoginCommandHandler : IRequestHandler<LoginCommand, Result<LoginResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly IKeycloakService _keycloakService;
    private readonly IOtpService _otpService;
    private readonly ITenantStatusService _tenantStatusService;

    public LoginCommandHandler(
        IUserRepository userRepository,
        IKeycloakService keycloakService,
        IOtpService otpService,
        ITenantStatusService tenantStatusService)
    {
        _userRepository = userRepository;
        _keycloakService = keycloakService;
        _otpService = otpService;
        _tenantStatusService = tenantStatusService;
    }

    public async Task<Result<LoginResponse>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var isValid = await _keycloakService.ValidateCredentialsAsync(
            request.Identifier, request.Password, cancellationToken);

        if (!isValid)
            return Error.Unauthorized("Invalid credentials.");

        var user = await _userRepository.GetByEmailAsync(request.Identifier, cancellationToken)
            ?? await _userRepository.GetByMobileAsync(request.Identifier, cancellationToken);

        if (user is null)
            return Error.Unauthorized("User not found.");

        if (!user.IsActive)
            return Error.Forbidden("Account is deactivated.");

        // FEATURE: closes the "nothing ever checks subscription expiry" gap (see
        // PROJECT-STATUS.md). SuperAdmin users have no TenantId and are exempt.
        //
        // FAIL-OPEN BY DESIGN: if the status check itself fails (Tenant-svc down,
        // network blip, misconfigured Internal:ApiKey), login is still allowed. The
        // alternative — fail-closed — would mean a transient Tenant-svc outage locks
        // EVERY tenant out of the entire platform simultaneously, which is a much worse
        // outcome than occasionally letting a handful of logins through during the
        // (hopefully short) window before an expired subscription is caught. This
        // tradeoff is a product decision or ops/monitoring can revisit if desired.
        if (user.TenantId.HasValue)
        {
            var status = await _tenantStatusService.GetStatusAsync(user.TenantId.Value, cancellationToken);
            if (status is not null && !status.IsUsable)
                return Error.Forbidden("Your organization's subscription has expired or been deactivated.");
        }

        var sessionToken = Guid.NewGuid().ToString("N");
        await _otpService.StoreSessionAsync(sessionToken, user.Id, cancellationToken);
        await _otpService.GenerateAndSendOtpAsync(MaskMobile(user.MobileNumber), cancellationToken);

        return new LoginResponse(null, null, MfaRequired: true, SessionToken: sessionToken);
    }

    private static string MaskMobile(string mobile)
        => mobile.Length > 7
            ? mobile[..4] + new string('*', mobile.Length - 7) + mobile[^3..]
            : mobile;
}
