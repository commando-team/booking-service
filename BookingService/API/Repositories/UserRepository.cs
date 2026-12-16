using API.Entities;
using API.Exceptions;
using MongoDB.Driver;

namespace API.Repositories;

public class UserRepository(IMongoDatabase db) : IUserRepository
{
    private const string CollectionName = "users";
    private readonly IMongoCollection<User> _collection = db.GetCollection<User>(CollectionName);

    public async Task AddAsync(User user)
    {
        try
        {
            await _collection.InsertOneAsync(user);
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            throw new ConflictException($"User with username '{user.Username}' already exists.");
        }
    }

    public async Task<User?> GetByUsernameAsync(string username)
    {
        return await _collection.Find(x => x.Username == username).FirstOrDefaultAsync();
    }

    public async Task<User?> GetByIdAsync(Guid id)
    {
        return await _collection.Find(x => x.Id == id).FirstOrDefaultAsync();
    }
}