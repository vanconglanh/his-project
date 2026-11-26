using Microsoft.EntityFrameworkCore;
using ProDiabHis.Domain.Entities;
using ProDiabHis.Domain.Entities.Bhyt;
using ProDiabHis.Domain.Entities.Pharmacy;

namespace ProDiabHis.Application.Auth;

/// <summary>Interface EF DbContext de tach biet Application khoi Infrastructure</summary>
public interface IApplicationDbContext
{
    // Auth / Security
    DbSet<User> Users { get; }
    DbSet<Branch> Branches { get; }
    DbSet<UserBranch> UserBranches { get; }
    DbSet<Role> Roles { get; }
    DbSet<Permission> Permissions { get; }
    DbSet<RolePermission> RolePermissions { get; }
    DbSet<Tenant> Tenants { get; }
    DbSet<UserRole> UserRoles { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<ExternalLogin> ExternalLogins { get; }
    DbSet<AuditLog> AuditLogs { get; }

    // Patient
    DbSet<Patient> Patients { get; }
    DbSet<Allergy> Allergies { get; }
    DbSet<Insurance> Insurances { get; }
    DbSet<EmergencyContact> EmergencyContacts { get; }
    DbSet<Consent> Consents { get; }
    DbSet<PatientGuardian> PatientGuardians { get; }

    // Encounter
    DbSet<Encounter> Encounters { get; }
    DbSet<EncounterDiagnosis> EncounterDiagnoses { get; }
    DbSet<EncounterAddendum> EncounterAddenda { get; }
    DbSet<Domain.Entities.VitalSigns> VitalSigns { get; }
    DbSet<EmrContent> EmrContents { get; }
    DbSet<EmrVersion> EmrVersions { get; }
    DbSet<EmrSignature> EmrSignatures { get; }
    DbSet<EmrTemplate> EmrTemplates { get; }

    // Lab / Rad / CLS
    DbSet<LabOrder> LabOrders { get; }
    DbSet<RadOrder> RadOrders { get; }
    DbSet<ClsUpload> ClsUploads { get; }
    DbSet<LabResult> LabResults { get; }
    DbSet<LabPartner> LabPartners { get; }
    DbSet<LabPartnerCost> LabPartnerCosts { get; }
    DbSet<LabPartnerReconciliation> LabPartnerReconciliations { get; }

    // Pharmacy
    DbSet<Drug> Drugs { get; }
    DbSet<Stock> Stocks { get; }
    DbSet<Prescription> Prescriptions { get; }
    DbSet<PrescriptionItem> PrescriptionItems { get; }
    // Dispense (diab_his_pha_dispenses) bo di 2026-08-21 (migration 9120): bang chet, khong
    // handler nghiep vu nao dung EF de ghi/doc cap phat thuoc — toan bo luong that dung Dapper
    // qua diab_his_pha_dispense_records (xem DispensingHandlers). Du lieu cu da duoc gop sang
    // dispense_records, bang goc van giu nguyen (khong drop) lam ban sao.
    DbSet<Supplier> Suppliers { get; }
    DbSet<PurchaseOrder> PurchaseOrders { get; }
    DbSet<Grn> Grns { get; }

    // Billing / Cashier
    DbSet<BillingService> BillingServices { get; }
    DbSet<ServicePackage> ServicePackages { get; }
    DbSet<PlannedService> PlannedServices { get; }
    DbSet<Domain.Entities.Billing> Billings { get; }
    DbSet<BillingItem> BillingItems { get; }
    DbSet<Voucher> Vouchers { get; }
    DbSet<VoucherUsage> VoucherUsages { get; }
    DbSet<Payment> Payments { get; }
    DbSet<QrCode> QrCodes { get; }
    DbSet<EInvoice> EInvoices { get; }
    DbSet<CashierShift> CashierShifts { get; }
    DbSet<ServiceBranchPrice> ServiceBranchPrices { get; }
    DbSet<Domain.Entities.Pharmacy.DrugBranchPrice> DrugBranchPrices { get; }

    // Notifications
    DbSet<Notification> Notifications { get; }
    DbSet<WebPushSubscription> WebPushSubscriptions { get; }
    DbSet<NotificationPreference> NotificationPreferences { get; }
    DbSet<VapidKey> VapidKeys { get; }

    // Portal
    DbSet<PortalAccount> PortalAccounts { get; }
    DbSet<PortalOtpLog> PortalOtpLogs { get; }
    DbSet<PortalSession> PortalSessions { get; }

    // Diabetes (Clinical)
    DbSet<DiabetesAssessment> DiabetesAssessments { get; }
    DbSet<DiabetesTemplate> DiabetesTemplates { get; }

    // API Partners
    DbSet<ApiPartner> ApiPartners { get; }

    // Multi-branch (Dot 5)
    DbSet<InternalReferral> InternalReferrals { get; }

    // BHYT
    DbSet<BhytExport> BhytExports { get; }
    DbSet<BhytExportItem> BhytExportItems { get; }
    DbSet<BhytReconcileUpload> BhytReconcileUploads { get; }
    DbSet<BhytReconcileItem> BhytReconcileItems { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
