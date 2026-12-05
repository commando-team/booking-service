using API.Entities;

namespace API.Interfaces;

public interface IAuthService
{
    Task<string> Authenticate(string username, string password);

    Task<User> GetUserById(Guid userId);
}