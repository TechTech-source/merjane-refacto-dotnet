using Refacto.DotNet.Controllers.Domain.Entities;

namespace Refacto.DotNet.Controllers.Application.Interfaces
{
    public interface IProductHandler
    {
        string ProductType { get; }
        void Handel(Product product);
    }
}
