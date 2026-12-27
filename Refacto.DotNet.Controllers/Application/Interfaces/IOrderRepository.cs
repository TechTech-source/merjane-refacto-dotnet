using Refacto.DotNet.Controllers.Domain.Entities;

namespace Refacto.DotNet.Controllers.Application.Interfaces
{
    public interface IOrderRepository
    {
        Task<Order?> FindOrderAsync(long orderId);
        Task SaveChangesAsync();
    }
}
