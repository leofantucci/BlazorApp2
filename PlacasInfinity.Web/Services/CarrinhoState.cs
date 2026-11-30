using System.Text.Json;
using Microsoft.JSInterop;

namespace PlacasInfinity.Web.Services;

/// <summary>
/// Carrinho por circuito Blazor, persistido no navegador para sobreviver ao login/cadastro.
/// O servidor sempre revalida preço e disponibilidade antes de criar a venda.
/// </summary>
public sealed class CarrinhoState
{
    private const string StorageKey = "placas-infinity-carrinho-v1";
    private readonly Dictionary<int, int> _quantidades = new();

    public event Action? Alterado;
    public int TotalItens => _quantidades.Values.Sum();
    public IReadOnlyDictionary<int, int> Itens => _quantidades;

    public int Quantidade(int produtoId) =>
        _quantidades.TryGetValue(produtoId, out var quantidade) ? quantidade : 0;

    public async Task CarregarAsync(IJSRuntime js)
    {
        try
        {
            var json = await js.InvokeAsync<string?>("placasCart.load", StorageKey);
            if (string.IsNullOrWhiteSpace(json)) return;
            var itens = JsonSerializer.Deserialize<Dictionary<int, int>>(json);
            if (itens is null) return;
            _quantidades.Clear();
            foreach (var item in itens.Where(x => x.Key > 0 && x.Value is > 0 and <= 50))
                _quantidades[item.Key] = item.Value;
            Alterado?.Invoke();
        }
        catch (JSException) { }
        catch (JsonException) { }
    }

    public async Task SalvarAsync(IJSRuntime js)
    {
        try
        {
            var json = JsonSerializer.Serialize(_quantidades);
            await js.InvokeVoidAsync("placasCart.save", StorageKey, json);
        }
        catch (JSException) { }
    }

    public void Adicionar(int produtoId) => Adicionar(produtoId, 1);

    public void Adicionar(int produtoId, int quantidade)
    {
        if (produtoId <= 0 || quantidade <= 0) return;
        var atual = Quantidade(produtoId);
        var novaQuantidade = Math.Min(50, atual + quantidade);
        if (novaQuantidade == atual) return;
        _quantidades[produtoId] = novaQuantidade;
        Alterado?.Invoke();
    }

    public void Remover(int produtoId)
    {
        if (!_quantidades.TryGetValue(produtoId, out var atual)) return;
        if (atual <= 1) _quantidades.Remove(produtoId);
        else _quantidades[produtoId] = atual - 1;
        Alterado?.Invoke();
    }

    public void Excluir(int produtoId)
    {
        if (_quantidades.Remove(produtoId)) Alterado?.Invoke();
    }

    public void Limpar()
    {
        if (_quantidades.Count == 0) return;
        _quantidades.Clear();
        Alterado?.Invoke();
    }
}
