using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Infrastructure.Persistence.Configurations;

public class PlannedServiceConfiguration : IEntityTypeConfiguration<PlannedService>
{
    public void Configure(EntityTypeBuilder<PlannedService> builder)
    {
        builder.ToTable("diab_his_enc_planned_services");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasMaxLength(36);
        builder.Property(x => x.TenantId).HasColumnName("tenant_id");
        builder.Property(x => x.EncounterId).HasColumnName("encounter_id").HasMaxLength(36);
        builder.Property(x => x.PatientId).HasColumnName("patient_id").HasMaxLength(36);
        builder.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(8).IsRequired();
        builder.Property(x => x.Code).HasColumnName("code").HasMaxLength(50).IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(300).IsRequired();
        builder.Property(x => x.Quantity).HasColumnName("quantity");
        builder.Property(x => x.Note).HasColumnName("note");
        builder.Property(x => x.IsFree).HasColumnName("is_free");
        builder.Property(x => x.Mode).HasColumnName("mode").HasMaxLength(16).IsRequired();
        builder.Property(x => x.PlannedDate).HasColumnName("planned_date");
        // Chan 2 noi cung dua 1 dich vu chi dinh truoc vao su dung
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(16).IsRequired().IsConcurrencyToken();
        builder.Property(x => x.ConvertedEncounterId).HasColumnName("converted_encounter_id").HasMaxLength(36);
        builder.Property(x => x.ConvertedOrderId).HasColumnName("converted_order_id").HasMaxLength(36);
        builder.Property(x => x.ConvertedBillingId).HasColumnName("converted_billing_id").HasMaxLength(36);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").HasMaxLength(36);
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").HasMaxLength(36);
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        builder.Property(x => x.DeletedBy).HasColumnName("deleted_by").HasMaxLength(36);
        builder.HasIndex(x => new { x.TenantId, x.PatientId, x.Status });
    }
}
