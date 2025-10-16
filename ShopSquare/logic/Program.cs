using LogicApp;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// EF Core + SQLite
builder.Services.AddDbContext<AppDb>(o =>
    o.UseSqlite(builder.Configuration.GetConnectionString("db")));

// CORS (gateway & optional vite)
var allowed = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(allowed).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

// Swagger
if (builder.Configuration.GetValue<bool>("Swagger:Enabled")) {
  builder.Services.AddEndpointsApiExplorer();
  builder.Services.AddSwaggerGen();
}

// In-memory cart store
builder.Services.AddSingleton<CartStore>();

builder.Services.Configure<JsonOptions>(o => { o.SerializerOptions.WriteIndented = false; });

var app = builder.Build();
app.UseCors();

if (app.Environment.IsDevelopment()) {
  app.UseSwagger();
  app.UseSwaggerUI();
}

// Ensure DB and seed
using (var scope = app.Services.CreateScope()) {
  var db = scope.ServiceProvider.GetRequiredService<AppDb>();
  db.Database.EnsureCreated();
  if (!db.Products.Any()) {
    db.Products.AddRange(
      new Product { Id = "p_phone", Name = "Smartphone X", Price = 299.99m, Tags = "electronics" },
      new Product { Id = "p_headset", Name = "Wireless Headset", Price = 59.99m, Tags = "audio" },
      new Product { Id = "p_mug", Name = "Ceramic Mug", Price = 9.90m, Tags = "kitchen" }
    );
    db.SaveChanges();
  }
}

// Health
app.MapGet("/health", () => Results.Json(new { ok = true, service = "logic" }));

// Products
app.MapGet("/products", async (AppDb db) => await db.Products.AsNoTracking().ToListAsync());
app.MapGet("/products/{id}", async (string id, AppDb db) =>
  await db.Products.FindAsync(id) is { } p ? Results.Ok(p) : Results.NotFound(new { error = "product_not_found" })
);

// Cart helpers
static decimal ComputeTotal(IEnumerable<CartItemDto> items, IEnumerable<Product> products)
  => items.Sum(i => (products.First(p => p.Id == i.ProductId).Price) * i.Qty);

string GetUserId(HttpRequest req) => req.Headers.TryGetValue("X-User-Id", out var v) ? v.ToString()
  : req.Query.TryGetValue("userId", out var q) ? q.ToString() : "demo_user";

app.MapGet("/cart", async (HttpRequest req, CartStore store, AppDb db) => {
  var uid = GetUserId(req);
  var items = store.Get(uid);
  var total = ComputeTotal(items, await db.Products.ToListAsync());
  return Results.Ok(new CartDto(items, total));
});

app.MapPost("/cart/items", async (HttpRequest req, CartStore store, AppDb db, CartItemDto item) => {
  var uid = GetUserId(req);
  if (await db.Products.FindAsync(item.ProductId) is null)
    return Results.BadRequest(new { error = "invalid_product" });

  var items = store.Get(uid);
  var existing = items.FirstOrDefault(i => i.ProductId == item.ProductId);
  if (existing is null) items.Add(new CartItemDto(item.ProductId, Math.Max(1, item.Qty)));
  else {
    items.Remove(existing);
    items.Add(new CartItemDto(existing.ProductId, existing.Qty + Math.Max(1, item.Qty)));
  }
  store.Set(uid, items.OrderBy(i => i.ProductId).ToList());
  var total = ComputeTotal(items, await db.Products.ToListAsync());
  return Results.Created($"/cart", new CartDto(items, total));
});

app.MapDelete("/cart/items/{productId}", async (HttpRequest req, CartStore store, AppDb db, string productId) => {
  var uid = GetUserId(req);
  var items = store.Get(uid).Where(i => i.ProductId != productId).ToList();
  store.Set(uid, items);
  var total = ComputeTotal(items, await db.Products.ToListAsync());
  return Results.Ok(new CartDto(items, total));
});

// Checkout
app.MapPost("/checkout", async (HttpRequest req, CartStore store, AppDb db) => {
  var uid = GetUserId(req);
  var items = store.Get(uid);
  if (!items.Any()) return Results.BadRequest(new { error = "empty_cart" });

  var prods = await db.Products.ToListAsync();
  var total = ComputeTotal(items, prods);
  var order = new Order { Id = Guid.NewGuid().ToString("N")[..8], Total = total };
  order.Items = items.Select(i => {
    var p = prods.First(x => x.Id == i.ProductId);
    return new OrderItem { ProductId = p.Id, Qty = i.Qty, Price = p.Price, OrderId = order.Id };
  }).ToList();
  db.Orders.Add(order);
  await db.SaveChangesAsync();

  store.Clear(uid);
  return Results.Created($"/orders/{order.Id}", new { orderId = order.Id, total = order.Total, status = "PLACED" });
});

app.MapGet("/orders", async (AppDb db) =>
  await db.Orders.Include(o => o.Items).OrderByDescending(o => o.CreatedAt).ToListAsync());

app.Run();
