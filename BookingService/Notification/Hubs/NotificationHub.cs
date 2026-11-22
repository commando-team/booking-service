using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;

namespace Notification.Hubs;

public class NotificationHub(ILogger<NotificationHub> logger) : Hub<INotificationClient>
{
    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirstValue(JwtRegisteredClaimNames.Sub)
                     ?? Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!string.IsNullOrWhiteSpace(userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
            logger.LogInformation("SignalR client {ConnectionId} connected and auto-subscribed to user {UserId}",
                Context.ConnectionId, userId);
        }
        else
        {
            logger.LogInformation("Anonymous SignalR client {ConnectionId} connected", Context.ConnectionId);
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (exception is not null)
        {
            logger.LogWarning(exception, "SignalR client {ConnectionId} disconnected with error", Context.ConnectionId);
        }
        else
        {
            logger.LogInformation("SignalR client {ConnectionId} disconnected", Context.ConnectionId);
        }

        await base.OnDisconnectedAsync(exception);
    }
    
    public async Task SubscribeToResource(string resourceId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, ResourceGroup(resourceId));
        logger.LogInformation("Client {ConnectionId} subscribed to resource {ResourceId}", Context.ConnectionId, resourceId);
    }

    public async Task UnsubscribeFromResource(string resourceId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, ResourceGroup(resourceId));
        logger.LogInformation("Client {ConnectionId} unsubscribed from resource {ResourceId}", Context.ConnectionId, resourceId);
    }

    public async Task SubscribeToUser(string userId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
        logger.LogInformation("Client {ConnectionId} subscribed to user {UserId}", Context.ConnectionId, userId);
    }
    
    public static string ResourceGroup(string resourceId) => $"resource:{resourceId}";
    public static string UserGroup(string userId) => $"user:{userId}";
}