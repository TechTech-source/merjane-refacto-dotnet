using Refacto.DotNet.Controllers.Application.Interfaces;
using Refacto.DotNet.Controllers.Domain.Entities;

namespace Refacto.DotNet.Controllers.Application.Services
{
    public class OrderService(IOrderRepository orders, IEnumerable<IProductHandler> handlers):IOrderService
    {
        public async Task ProcessOrderAsync(long orderId)
        {
            Order order = await orders.FindOrderAsync(orderId)
                ?? throw new InvalidOperationException($"Order {orderId} not found.");

            foreach (Product product in order.Items ?? [])
            {
                IProductHandler? processor = handlers.SingleOrDefault(p => p.ProductType == product.Type);
                processor?.Handel(product);
                await orders.SaveChangesAsync();
            }
        }
    }
}
