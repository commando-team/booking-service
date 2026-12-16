using MongoDB.Bson.Serialization.Attributes;

namespace API.Entities;

public class BookableResource
{
    [BsonId]
    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }

    public string Name { get; private set; }
    public int WorkStartMinute { get; private set; }
    public int WorkEndMinute { get; private set; }
    public bool AllowWeekends { get; private set; }
    public int BufferMinutes { get; private set; }

    [BsonConstructor]
    public BookableResource(
        Guid id,
        Guid ownerId,
        string name,
        int workStartMinute = 0,
        int workEndMinute = 1440,
        bool allowWeekends = true,
        int bufferMinutes = 0)
    {
        Id = id;
        OwnerId = ownerId;
        Name = name;
        WorkStartMinute = workStartMinute;
        WorkEndMinute = workEndMinute;
        AllowWeekends = allowWeekends;
        BufferMinutes = bufferMinutes;
    }

    public BookableResource(
        Guid ownerId,
        string name,
        int workStartMinute = 0,
        int workEndMinute = 1440,
        bool allowWeekends = true,
        int bufferMinutes = 0)
        : this(Guid.NewGuid(), ownerId, name, workStartMinute, workEndMinute, allowWeekends, bufferMinutes)
    {
    }

    public void Update(
        string name,
        int workStartMinute = 0,
        int workEndMinute = 1440,
        bool allowWeekends = true,
        int bufferMinutes = 0)
    {
        Name = name;
        WorkStartMinute = workStartMinute;
        WorkEndMinute = workEndMinute;
        AllowWeekends = allowWeekends;
        BufferMinutes = bufferMinutes;
    }
}