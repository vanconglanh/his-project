using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly);
        });

        // Danh muc hanh chinh (reference data, cache 24h) - dung cho API catalog + validator dia chi BN.
        services.AddScoped<Catalog.IAdministrativeCatalog, Catalog.AdministrativeCatalog>();
        services.AddScoped<CLS.ClsOrderSheetStore>();
        services.AddScoped<CLS.IClsPriceLookup, CLS.ClsPriceLookup>();
        services.AddScoped<CLS.IPlannedServices, CLS.PlannedServices>();

        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        // [BUG-003] Message mac dinh cua FluentValidation (NotEmpty, EmailAddress, ...)
        // phai la tieng Viet co dau theo CLAUDE.md. Cau hinh 1 lan duy nhat o day
        // thay vi lap .WithMessage(...) o tung rule cua tung validator.
        Common.FluentValidationVietnameseSetup.Configure();

        // Kich hoat FluentValidation trong pipeline MediatR — thieu dong nay thi
        // moi validator dang ky se KHONG bao gio duoc chay (dead-code).
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

        // [G03] Chan moi command ghi len benh an da khoa (DONE/CANCELLED).
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(Common.Behaviors.EncounterLockBehavior<,>));

        return services;
    }
}
