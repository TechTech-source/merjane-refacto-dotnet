using Microsoft.AspNetCore.Mvc;
using Refacto.DotNet.Controllers.Application.Interfaces;
using Refacto.DotNet.Controllers.Dtos.Product;

namespace Refacto.DotNet.Controllers.Controllers
{
    [ApiController]
    [Route("orders")]
    public class OrdersController(IOrderService orderService) : ControllerBase
    {

        [HttpPost("{orderId}/processOrder")]
        [ProducesResponseType(200)]
        public async Task<ActionResult<ProcessOrderResponse>> ProcessOrder(long orderId)
        {
            await orderService.ProcessOrderAsync(orderId);
            return new ProcessOrderResponse(orderId);
        }
    }
}
