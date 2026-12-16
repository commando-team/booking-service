using API.Entities;
using API.Exceptions;
using API.Interfaces;
using API.Repositories;
using API.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;

namespace API.Tests.Unit;

[TestFixture]
public sealed class AuthServiceTests
{
    private Mock<IUserRepository> _users = null!;
    private Mock<IPasswordHasher> _passwordHasher = null!;
    private Mock<IJwtService> _jwt = null!;
    private AuthService _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _users = new Mock<IUserRepository>();
        _passwordHasher = new Mock<IPasswordHasher>();
        _jwt = new Mock<IJwtService>();
        _sut = new AuthService(
            _users.Object,
            _passwordHasher.Object,
            _jwt.Object,
            NullLogger<AuthService>.Instance);
    }

    [TestCase("", "password")]
    [TestCase(" ", "password")]
    [TestCase("alice", "")]
    [TestCase("alice", " ")]
    public void Authenticate_WhenCredentialsAreBlank_ThrowsBadRequest(string username, string password)
    {
        Assert.That(async () => await _sut.Authenticate(username, password), Throws.TypeOf<BadRequestException>());
        _users.Verify(x => x.GetByUsernameAsync(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task Authenticate_WhenUserIsNew_HashesPasswordStoresUserAndReturnsToken()
    {
        const string username = "alice";
        const string password = "secret";
        const string hash = "hashed-secret";
        const string token = "jwt-token";
        User? created = null;

        _users.Setup(x => x.GetByUsernameAsync(username)).ReturnsAsync((User?)null);
        _passwordHasher.Setup(x => x.Hash(password)).Returns(hash);
        _users.Setup(x => x.AddAsync(It.IsAny<User>()))
            .Callback<User>(user => created = user)
            .Returns(Task.CompletedTask);
        _jwt.Setup(x => x.GenerateToken(It.IsAny<Guid>())).Returns(token);

        var result = await _sut.Authenticate(username, password);

        Assert.That(result, Is.EqualTo(token));
        Assert.That(created, Is.Not.Null);
        Assert.That(created!.Username, Is.EqualTo(username));
        Assert.That(created.PasswordHash, Is.EqualTo(hash));
        _jwt.Verify(x => x.GenerateToken(created.Id), Times.Once);
    }

    [Test]
    public async Task Authenticate_WhenPasswordMatches_AuthenticatesExistingUserWithoutCreatingAnother()
    {
        const string username = "alice";
        const string password = "secret";
        var user = new User(username, "stored-hash");
        _users.Setup(x => x.GetByUsernameAsync(username)).ReturnsAsync(user);
        _passwordHasher.Setup(x => x.Verify(password, user.PasswordHash)).Returns(true);
        _jwt.Setup(x => x.GenerateToken(user.Id)).Returns("jwt-token");

        var result = await _sut.Authenticate(username, password);

        Assert.That(result, Is.EqualTo("jwt-token"));
        _users.Verify(x => x.AddAsync(It.IsAny<User>()), Times.Never);
        _passwordHasher.Verify(x => x.Hash(It.IsAny<string>()), Times.Never);
        _jwt.Verify(x => x.GenerateToken(user.Id), Times.Once);
    }

    [Test]
    public void Authenticate_WhenPasswordDoesNotMatch_ThrowsBadRequest()
    {
        var user = new User("alice", "stored-hash");
        _users.Setup(x => x.GetByUsernameAsync(user.Username)).ReturnsAsync(user);
        _passwordHasher.Setup(x => x.Verify("wrong", user.PasswordHash)).Returns(false);

        Assert.That(async () => await _sut.Authenticate(user.Username, "wrong"), Throws.TypeOf<BadRequestException>());
        _users.Verify(x => x.AddAsync(It.IsAny<User>()), Times.Never);
        _jwt.Verify(x => x.GenerateToken(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public void Authenticate_WhenConcurrentRegistrationHitsDuplicateKey_PropagatesConflict()
    {
        const string username = "alice";
        const string password = "secret";

        _users.Setup(x => x.GetByUsernameAsync(username)).ReturnsAsync((User?)null);
        _passwordHasher.Setup(x => x.Hash(password)).Returns("hashed-secret");
        _users.Setup(x => x.AddAsync(It.IsAny<User>()))
            .ThrowsAsync(new ConflictException("User already exists."));

        Assert.That(
            async () => await _sut.Authenticate(username, password),
            Throws.TypeOf<ConflictException>());

        _jwt.Verify(x => x.GenerateToken(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public async Task GetUserById_WhenUserExists_ReturnsUser()
    {
        var user = new User("alice", "hash");
        _users.Setup(x => x.GetByIdAsync(user.Id)).ReturnsAsync(user);

        var result = await _sut.GetUserById(user.Id);

        Assert.That(result, Is.SameAs(user));
    }

    [Test]
    public void GetUserById_WhenUserDoesNotExist_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        _users.Setup(x => x.GetByIdAsync(userId)).ReturnsAsync((User?)null);

        Assert.That(async () => await _sut.GetUserById(userId), Throws.TypeOf<NotFoundException>());
    }
}