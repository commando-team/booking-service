using API.Entities;
using API.Exceptions;
using API.Interfaces;
using API.Repositories;

namespace API.Services;

public class AuthService(
    IUserRepository userRepository,
    IPasswordHasher passwordHasher,
    IJwtService jwtService,
    ILogger<AuthService> logger
) : IAuthService
{
    public async Task<string> Authenticate(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            throw new BadRequestException("Username and password must not be empty.");

        var user = await userRepository.GetByUsernameAsync(username);
        if (user is null)
        {
            var passwordHash = passwordHasher.Hash(password);
            user = new User(username, passwordHash);

            await userRepository.AddAsync(user);
            logger.LogInformation("Registered new user {UserId} with username {Username}", user.Id, username);
        }
        else if (!passwordHasher.Verify(password, user.PasswordHash))
        {
            logger.LogWarning("Failed login attempt for username {Username}", username);
            throw new BadRequestException("Incorrect username or password.");
        }
        else
        {
            logger.LogInformation("User {UserId} ({Username}) authenticated successfully", user.Id, username);
        }

        return jwtService.GenerateToken(user.Id);
    }

    public async Task<User> GetUserById(Guid userId)
    {
        var user = await userRepository.GetByIdAsync(userId);
        if (user is null)
        {
            throw new NotFoundException($"User with ID {userId} was not found.");
        }

        return user;
    }
}