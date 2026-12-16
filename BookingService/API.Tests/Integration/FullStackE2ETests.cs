extern alias NotificationApp;
extern alias WorkerApp;

using System.Net.Http.Headers;
using System.Net.Http.Json;
using API.Dto.Auth;
using API.Dto.Booking;
using API.Dto.Resource;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using MongoDB.Driver;
using NUnit.Framework;
using Shared.Enums;
using Shared.Events;

namespace API.Tests.Integration;

[TestFixture]
[NonParallelizable]
public sealed class FullStackE2ETests
{
    private const string JwtKey = "e2e-test-jwt-key-that-is-at-least-32-characters";

    private IContainer _mongo = null!;
    private IContainer _rabbit = null!;
    private ApiE2EFactory _apiFactory = null!;
    private WorkerE2EFactory _workerFactory = null!;
    private NotificationE2EFactory _notificationFactory = null!;
    private HttpClient _apiClient = null!;
    private HttpClient _workerClient = null!;
    private HttpClient _notificationClient = null!;
    private IBusControl _probeBus = null!;
    private HubConnection _hub = null!;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _mongo = new ContainerBuilder("mongo:7.0")
            .WithPortBinding(27017, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(27017))
            .Build();

        _rabbit = new ContainerBuilder("rabbitmq:4.3.7-management")
            .WithEnvironment("RABBITMQ_DEFAULT_USER", "guest")
            .WithEnvironment("RABBITMQ_DEFAULT_PASS", "guest")
            .WithPortBinding(5672, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(5672))
            .Build();

        await _mongo.StartAsync();
        await _rabbit.StartAsync();

        var mongoConnection = $"mongodb://localhost:{_mongo.GetMappedPublicPort(27017)}";
        var rabbitPort = _rabbit.GetMappedPublicPort(5672);

        _apiFactory = new ApiE2EFactory(mongoConnection, rabbitPort);
        _workerFactory = new WorkerE2EFactory(mongoConnection, rabbitPort);
        _notificationFactory = new NotificationE2EFactory(rabbitPort);

        _apiClient = _apiFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        _workerClient = _workerFactory.CreateClient();
        _notificationClient = _notificationFactory.CreateClient();

        await StartProbeBusAsync(rabbitPort);
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        _apiClient?.Dispose();
        _workerClient?.Dispose();
        _notificationClient?.Dispose();
        _apiFactory?.Dispose();
        _workerFactory?.Dispose();
        _notificationFactory?.Dispose();

        if (_probeBus is not null)
        {
            await _probeBus.StopAsync();
        }

        if (_rabbit is not null)
        {
            await _rabbit.DisposeAsync();
        }

        if (_mongo is not null)
        {
            await _mongo.DisposeAsync();
        }
    }

    [TearDown]
    public async Task TearDownHub()
    {
        if (_hub is not null)
        {
            await _hub.DisposeAsync();
        }
    }

    [Test]
    public async Task MongoIndexes_AreCreatedAndEnforceUniqueUsername()
    {
        var mongoConnection = $"mongodb://localhost:{_mongo.GetMappedPublicPort(27017)}";
        var database = new MongoClient(mongoConnection).GetDatabase("booking-service");
        var usersCollection = database.GetCollection<API.Entities.User>("users");

        var indexes = await (await usersCollection.Indexes.ListAsync()).ToListAsync();
        Assert.That(
            indexes.Any(idx => idx["name"] == "ux_users_username" && idx["unique"].AsBoolean),
            Is.True);

        var repository = new API.Repositories.UserRepository(database);
        var username = $"race-user-{Guid.NewGuid():N}";
        await repository.AddAsync(new API.Entities.User(username, "hash-1"));

        Assert.That(
            async () => await repository.AddAsync(new API.Entities.User(username, "hash-2")),
            Throws.TypeOf<API.Exceptions.ConflictException>());
    }

    [Test]
    public async Task BookingFlow_PublishesEvents_PersistsInMongo_AutoCancelsAndNotifiesSignalR()
    {
        var authResponse = await PostJsonAsync<AuthResponse>(
            "/api/auth",
            new AuthRequest("e2e-user", "e2e-password"));

        _apiClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", authResponse.Token);

        var me = await GetJsonAsync<UserMeResponse>("/api/auth/me");

        var resourceId = await PostJsonAsync<Guid>(
            "/api/resources",
            new CreateResourceRequest("E2E meeting room"));

        var createdNotification = NewSignal<TypedBookingMessage>();
        var statusNotification = NewSignal<TypedBookingMessage>();
        var cancelledNotification = NewSignal<TypedBookingMessage>();
        var releasedNotification = NewSignal<NotificationApp::Notification.Hubs.SlotReleasedMessage>();
        var bookingId = Guid.Empty;

        _hub = new HubConnectionBuilder()
            .WithUrl(
                new Uri(_notificationFactory.Server.BaseAddress!, "/notification"),
                options =>
                {
                    options.Transports = HttpTransportType.LongPolling;
                    options.AccessTokenProvider = () => Task.FromResult<string?>(authResponse.Token);
                    options.HttpMessageHandlerFactory = _ => _notificationFactory.Server.CreateHandler();
                })
            .Build();

        _hub.On<NotificationApp::Notification.Hubs.BookingNotificationMessage>("OnBookingCreated", message =>
        {
            if (message.UserId == me.Id && (bookingId == Guid.Empty || message.BookingId == bookingId))
            {
                createdNotification.TrySetResult(new TypedBookingMessage(message));
            }
        });
        _hub.On<NotificationApp::Notification.Hubs.BookingNotificationMessage>("OnBookingStatusChanged", message =>
        {
            if (message.BookingId == bookingId)
            {
                statusNotification.TrySetResult(new TypedBookingMessage(message));
            }
        });
        _hub.On<NotificationApp::Notification.Hubs.BookingNotificationMessage>("OnBookingCancelled", message =>
        {
            if (message.BookingId == bookingId)
            {
                cancelledNotification.TrySetResult(new TypedBookingMessage(message));
            }
        });
        _hub.On<NotificationApp::Notification.Hubs.SlotReleasedMessage>("OnSlotReleased", message =>
        {
            if (message.ResourceId == resourceId)
            {
                releasedNotification.TrySetResult(message);
            }
        });

        await _hub.StartAsync();
        await _hub.InvokeAsync("SubscribeToUser", me.Id.ToString());

        var from = DateTimeOffset.UtcNow.AddSeconds(4);
        var to = from.AddMinutes(10);
        var createBookingResponse = await _apiClient.PostAsJsonAsync(
            "/api/bookings",
            new CreateBookingRequest(resourceId, from, to));
        createBookingResponse.EnsureSuccessStatusCode();
        bookingId = await createBookingResponse.Content.ReadFromJsonAsync<Guid>();

        var createdEvent = await _createdEvent.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.That(createdEvent.BookingId, Is.EqualTo(bookingId));
        Assert.That(createdEvent.ResourceId, Is.EqualTo(resourceId));

        var createdSignal = await createdNotification.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.That(createdSignal.Status, Is.EqualTo(BookingStatus.Pending));

        var storedPending = await WaitForBookingAsync(bookingId, BookingStatus.Pending);
        Assert.That(storedPending, Is.Not.Null);

        var statusEvent = await _statusEvent.Task.WaitAsync(TimeSpan.FromSeconds(45));
        Assert.That(statusEvent.BookingId, Is.EqualTo(bookingId));
        Assert.That(statusEvent.Status, Is.EqualTo(BookingStatus.AutoCancelled));

        var storedCancelled = await WaitForBookingAsync(bookingId, BookingStatus.AutoCancelled);
        Assert.That(storedCancelled, Is.Not.Null);

        var statusSignal = await statusNotification.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.That(statusSignal.Status, Is.EqualTo(BookingStatus.AutoCancelled));

        var cancelledSignal = await cancelledNotification.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.That(cancelledSignal.Status, Is.EqualTo(BookingStatus.Cancelled));

        var releasedSignal = await releasedNotification.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.That(releasedSignal.ResourceId, Is.EqualTo(resourceId));
    }

    private readonly TaskCompletionSource<BookingCreatedEvent> _createdEvent =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly TaskCompletionSource<BookingStatusChangedEvent> _statusEvent =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private async Task StartProbeBusAsync(int rabbitPort)
    {
        _probeBus = Bus.Factory.CreateUsingRabbitMq(configurator =>
        {
            configurator.Host("localhost", (ushort)rabbitPort, "/", host =>
            {
                host.Username("guest");
                host.Password("guest");
            });

            configurator.ReceiveEndpoint($"e2e-probe-{Guid.NewGuid():N}", endpoint =>
            {
                endpoint.AutoDelete = true;
                endpoint.Durable = false;
                endpoint.Handler<BookingCreatedEvent>(context =>
                {
                    _createdEvent.TrySetResult(context.Message);
                    return Task.CompletedTask;
                });
                endpoint.Handler<BookingStatusChangedEvent>(context =>
                {
                    if (context.Message.Status == BookingStatus.AutoCancelled)
                    {
                        _statusEvent.TrySetResult(context.Message);
                    }

                    return Task.CompletedTask;
                });
            });
        });

        await _probeBus.StartAsync();
    }

    private async Task<T> PostJsonAsync<T>(string url, object body)
    {
        var response = await _apiClient.PostAsJsonAsync(url, body);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task<T> GetJsonAsync<T>(string url)
    {
        var response = await _apiClient.GetAsync(url);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task<API.Entities.Booking?> WaitForBookingAsync(Guid bookingId, BookingStatus status)
    {
        var mongoConnection = $"mongodb://localhost:{_mongo.GetMappedPublicPort(27017)}";
        var database = new MongoClient(mongoConnection).GetDatabase("booking-service");
        var collection = database.GetCollection<API.Entities.Booking>("bookings");
        var deadline = DateTime.UtcNow.AddSeconds(45);

        while (DateTime.UtcNow < deadline)
        {
            var booking = await collection.Find(x => x.Id == bookingId).FirstOrDefaultAsync();
            if (booking?.Status == status)
            {
                return booking;
            }

            await Task.Delay(250);
        }

        return null;
    }

    private static TaskCompletionSource<T> NewSignal<T>() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed record TypedBookingMessage(NotificationApp::Notification.Hubs.BookingNotificationMessage Message)
    {
        public BookingStatus Status => Message.Status;
    }

    private sealed class ApiE2EFactory(string mongoConnection, int rabbitPort) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Mongo", mongoConnection);
            builder.UseSetting("RabbitMQ:Host", "localhost");
            builder.UseSetting("RabbitMQ:Port", rabbitPort.ToString());
            builder.UseSetting("RabbitMQ:Username", "guest");
            builder.UseSetting("RabbitMQ:Password", "guest");
            builder.UseSetting("Jwt:Key", JwtKey);
            builder.UseSetting("Jwt:Issuer", "booking-service-e2e");
            builder.UseSetting("Jwt:Audience", "booking-service-e2e-client");
        }
    }

    private sealed class WorkerE2EFactory(string mongoConnection, int rabbitPort) : WebApplicationFactory<WorkerApp::WorkerProgram>
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Mongo", mongoConnection);
            builder.UseSetting("RabbitMQ:Host", "localhost");
            builder.UseSetting("RabbitMQ:Port", rabbitPort.ToString());
            builder.UseSetting("RabbitMQ:Username", "guest");
            builder.UseSetting("RabbitMQ:Password", "guest");
            builder.UseSetting("Worker:ScanIntervalSeconds", "1");
            builder.UseSetting("Worker:ExpirationMinutes", "0");
            builder.UseSetting("Worker:LeaseDurationSeconds", "5");
        }
    }

    private sealed class NotificationE2EFactory(int rabbitPort) : WebApplicationFactory<NotificationApp::NotificationProgram>
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("RabbitMQ:Host", "localhost");
            builder.UseSetting("RabbitMQ:Port", rabbitPort.ToString());
            builder.UseSetting("RabbitMQ:Username", "guest");
            builder.UseSetting("RabbitMQ:Password", "guest");
            builder.UseSetting("Jwt:Key", JwtKey);
            builder.UseSetting("Jwt:Issuer", "booking-service-e2e");
            builder.UseSetting("Jwt:Audience", "booking-service-e2e-client");
        }
    }
}