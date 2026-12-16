using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Planned one-time checkout. The items, prices and included course versions are copied into the order; the provider payment reference is held on the same row. No card data.</summary>
public sealed class PurchaseOrder
{
    public Guid OrderId { get; set; }
    public Guid BuyerId { get; set; }
    public string Status { get; set; } = "Pending";
    public string Currency { get; set; } = default!;
    public decimal TotalAmount { get; set; }
    public decimal RefundedAmount { get; set; } = 0m;
    public string CheckoutKey { get; set; } = default!;
    public string ItemsJson { get; set; } = default!;
    public string? Provider { get; set; }
    public string? ProviderPaymentId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("PurchaseOrder", "commerce", t =>
        {
            t.HasCheckConstraint("CK_PurchaseOrder_Status", "[Status] IN (N'Pending', N'Paid', N'Partially refunded', N'Refunded', N'Failed', N'Cancelled')");
            t.HasCheckConstraint("CK_PurchaseOrder_ItemsJson", "ISJSON([ItemsJson], ARRAY)=1");
            t.HasCheckConstraint("CK_PurchaseOrder_ItemsPresent", "JSON_PATH_EXISTS([ItemsJson], '$[0]')=1");
            t.HasCheckConstraint("CK_PurchaseOrder_Amounts", "[TotalAmount]>=0 AND [RefundedAmount] BETWEEN 0 AND [TotalAmount]");
            t.HasCheckConstraint("CK_PurchaseOrder_Payment", "([Status] IN (N'Paid',N'Partially refunded',N'Refunded') AND [Provider] IS NOT NULL AND [ProviderPaymentId] IS NOT NULL AND [PaidAt] IS NOT NULL) OR [Status] NOT IN (N'Paid',N'Partially refunded',N'Refunded')");
            t.HasCheckConstraint("CK_PurchaseOrder_Refund", "([Status]=N'Partially refunded' AND [RefundedAmount]>0 AND [RefundedAmount]<[TotalAmount]) OR ([Status]=N'Refunded' AND [RefundedAmount]=[TotalAmount]) OR ([Status] NOT IN (N'Partially refunded',N'Refunded') AND [RefundedAmount]=0)");
        });
        builder.HasKey("OrderId").HasName("PK_PurchaseOrder");
        builder.HasAlternateKey("BuyerId", "CheckoutKey").HasName("UQ_PurchaseOrder_Checkout");
        builder.Property<Guid>("OrderId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("BuyerId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("Status").HasColumnType("nvarchar(20)").IsRequired().HasDefaultValueSql("N'Pending'");
        builder.Property<string>("Currency").HasColumnType("char(3)").IsRequired();
        builder.Property<decimal>("TotalAmount").HasColumnType("decimal(19,4)").IsRequired();
        builder.Property<decimal>("RefundedAmount").HasColumnType("decimal(19,4)").IsRequired().HasDefaultValueSql("0");
        builder.Property<string>("CheckoutKey").HasColumnType("nvarchar(100)").IsRequired();
        builder.Property<string>("ItemsJson").HasColumnType("nvarchar(max)").IsRequired();
        builder.Property<string?>("Provider").HasColumnType("nvarchar(40)");
        builder.Property<string?>("ProviderPaymentId").HasColumnType("nvarchar(160)");
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime?>("PaidAt").HasColumnType("datetime2(3)");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.HasIndex(new[] { "Provider", "ProviderPaymentId" }, "UX_PurchaseOrder_ProviderPayment").HasDatabaseName("UX_PurchaseOrder_ProviderPayment").IsUnique().HasFilter("[ProviderPaymentId] IS NOT NULL");
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("BuyerId").HasPrincipalKey("UserId").HasConstraintName("FK_PurchaseOrder_BuyerId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
    }
}
