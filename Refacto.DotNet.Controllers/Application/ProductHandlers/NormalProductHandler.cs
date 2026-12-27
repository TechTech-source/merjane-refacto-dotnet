using Refacto.DotNet.Controllers.Application.Interfaces;
using Refacto.DotNet.Controllers.Domain.Entities;

namespace Refacto.DotNet.Controllers.Application.ProductHandlers
{
    public class NormalProductHandler(INotificationService notificationService):IProductHandler
    {
        public string ProductType => ProductTypes.Normal;
        public void Handel(Product product)
        {
            if (product.Available > 0)
            {
                product.Available--;
            }
            else if (product.LeadTime > 0)
            {
                notificationService.SendDelayNotification(product.LeadTime, product.Name!);
            }
        }
    }
}
