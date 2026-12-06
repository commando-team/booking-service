using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;

namespace Notification.Hubs;

public class NotificationHub : Hub<INotificationClient>
{
    public static string UserGroup(Guid userId) => $"user:{userId}";

    public override async Task OnConnectedAsync()
    {
        var sub = Context.User?.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (Guid.TryParse(sub, out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
        }

        await base.OnConnectedAsync();
    }

    public async Task SubscribeToResource(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(resourceId) ||
            resourceId.StartsWith("user:", StringComparison.OrdinalIgnoreCase))
        {
            throw new HubException("Invalid resource ID.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, resourceId);
    }

    public async Task UnsubscribeFromResource(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(resourceId) ||
            resourceId.StartsWith("user:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, resourceId);
    }
}