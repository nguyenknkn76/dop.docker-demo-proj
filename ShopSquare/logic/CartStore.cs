using System.Collections.Concurrent;

namespace LogicApp;

public record CartItemDto(string ProductId, int Qty);
public record CartDto(List<CartItemDto> Items, decimal Total);

public class CartStore {
  private readonly ConcurrentDictionary<string, List<CartItemDto>> _carts = new();
  public List<CartItemDto> Get(string userId) => _carts.GetOrAdd(userId, _ => new());
  public void Set(string userId, List<CartItemDto> items) => _carts[userId] = items;
  public void Clear(string userId) => _carts[userId] = new();
}
