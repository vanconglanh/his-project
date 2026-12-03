using Xunit;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.Routing;

namespace ProDiabHis.UnitTests;

// Route template khong duoc dung tham so ten 'action'/'controller' (ASP.NET Core crash luc khoi dong).
public class RouteParamNamesTests
{
    [Fact]
    public void No_route_template_uses_reserved_parameter_names()
    {
        var asm = typeof(ProDiabHis.Api.Controllers.WarehouseApprovalsController).Assembly;
        var bad = asm.GetTypes()
            .SelectMany(t => t.GetMethods().Cast<MemberInfo>().Append(t))
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>().Select(a => a.Template)
                .Concat(m.GetCustomAttributes<Microsoft.AspNetCore.Mvc.RouteAttribute>().Select(a => a.Template)))
            .Where(t => t != null && (t.Contains("{action") || t.Contains("{controller")))
            .ToList();
        Assert.Empty(bad);
    }
}
