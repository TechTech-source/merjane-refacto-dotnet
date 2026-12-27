using Microsoft.EntityFrameworkCore;
using Refacto.DotNet.Controllers.Application.Interfaces;
using Refacto.DotNet.Controllers.Domain.Entities;

namespace Refacto.DotNet.Controllers.Infrastructure.Persistence
{
    public class OrderRepository(AppDbContext context):IOrderRepository
    {
        public Task<Order?> FindOrderAsync(long orderId)
        {
            return context.Orders.Include(o => o.Items).SingleOrDefaultAsync(o => o.Id == orderId);
        }

        public Task SaveChangesAsync()
        {
            return context.SaveChangesAsync();
        }
    }
}
