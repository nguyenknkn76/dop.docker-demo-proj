using Microsoft.EntityFrameworkCore;

namespace LogicApp;

public class Product {
  public string Id { get; set; } = default!;
  public string Name { get; set; } = default!;
  public decimal Price { get; set; }
  public string Tags { get; set; } = "";
}

public class Order {
  public string Id { get; set; } = default!;
  public decimal Total { get; set; }
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
  public List<OrderItem> Items { get; set; } = new();
}

public class OrderItem {
  public int Id { get; set; }
  public string ProductId { get; set; } = default!;
  public int Qty { get; set; }
  public decimal Price { get; set; }
  public string OrderId { get; set; } = default!;
  public Order? Order { get; set; }
}

public class AppDb : DbContext {
  public AppDb(DbContextOptions<AppDb> opts) : base(opts) { }
  public DbSet<Product> Products => Set<Product>();
  public DbSet<Order> Orders => Set<Order>();
  public DbSet<OrderItem> OrderItems => Set<OrderItem>();

  protected override void OnModelCreating(ModelBuilder b) {
    b.Entity<Product>().HasKey(p => p.Id);
    b.Entity<Order>().HasKey(o => o.Id);
    b.Entity<OrderItem>().HasKey(i => i.Id);
    b.Entity<Order>()
      .HasMany(o => o.Items)
      .WithOne(i => i.Order!)
      .HasForeignKey(i => i.OrderId);
  }
}
