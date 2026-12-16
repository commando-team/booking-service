using API.Dto.Common;
using API.Dto.Resource;

namespace API.Interfaces;

public interface IResourceService
{
    Task<PagedResult<GetResourceResponse>> GetResources(GetResourcesFilterQuery filter);

    Task<GetResourceResponse> GetResource(Guid resourceId);

    Task<Guid> CreateResource(
        string name,
        int workStartMinute = 0,
        int workEndMinute = 1440,
        bool allowWeekends = true,
        int bufferMinutes = 0);

    Task UpdateResource(
        Guid resourceId,
        string name,
        int workStartMinute = 0,
        int workEndMinute = 1440,
        bool allowWeekends = true,
        int bufferMinutes = 0);

    Task DeleteResource(Guid resourceId);
}