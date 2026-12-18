using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Security;

namespace SchoolMS.Web.Security;

/// <summary>
/// The signed-in user for the current request or Blazor circuit. Background services get an
/// anonymous principal and are recorded as "system".
/// </summary>
public sealed class CurrentUser : ICurrentUser
{
    public ClaimsPrincipal Principal { get; set; } = new(new ClaimsIdentity());

    public Guid? UserId => Guid.TryParse(Principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    public string UserName => Principal.Identity?.IsAuthenticated == true ? Principal.Identity.Name ?? "unknown" : "system";
    public bool IsAuthenticated => Principal.Identity?.IsAuthenticated == true;
    public Guid? StaffId => Guid.TryParse(Principal.FindFirstValue(AppClaimsPrincipalFactory.StaffIdClaim), out var id) ? id : null;
    public bool IsInRole(string role) => Principal.IsInRole(role);
    public bool HasPermission(string permission) => Principal.HasClaim(Permissions.ClaimType, permission);
}

/// <summary>Keeps <see cref="CurrentUser"/> in sync with the circuit's authentication state.</summary>
public sealed class UserCircuitHandler(AuthenticationStateProvider authStateProvider, CurrentUser currentUser) : CircuitHandler, IDisposable
{
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        authStateProvider.AuthenticationStateChanged += OnAuthenticationChanged;
        return base.OnCircuitOpenedAsync(circuit, cancellationToken);
    }

    public override async Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        var state = await authStateProvider.GetAuthenticationStateAsync();
        currentUser.Principal = state.User;
    }

    private void OnAuthenticationChanged(Task<AuthenticationState> task) => _ = UpdateAsync(task);

    private async Task UpdateAsync(Task<AuthenticationState> task)
    {
        try { currentUser.Principal = (await task).User; }
        catch { /* keep the previous principal */ }
    }

    public void Dispose() => authStateProvider.AuthenticationStateChanged -= OnAuthenticationChanged;
}

/// <summary>For static SSR requests and minimal APIs: copy HttpContext.User into <see cref="CurrentUser"/>.</summary>
public sealed class CurrentUserMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context, CurrentUser currentUser)
    {
        currentUser.Principal = context.User;
        return next(context);
    }
}
