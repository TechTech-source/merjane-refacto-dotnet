namespace Refacto.DotNet.Controllers.Application.Interfaces
{
    public interface IOrderService
    {
        Task ProcessOrderAsync(long orderId);
    }
}
