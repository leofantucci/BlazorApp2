using System;

namespace TechToysDominio
{
    public class VendaItem
    {
        public int Id { get; set; }
        public int ProdutoId { get; set; }
        public Produto Produto { get; set; } = null!;
        public int Quantidade { get; set; }
        public double? ValorUnitario { get; set; }

        public double Calcular_Subtotal()
        {
            return (ValorUnitario ?? Produto?.Valor_Venda ?? 0) * Quantidade;
        }

        public double Calcular_Custo_Producao()
        {
            return Produto == null ? 0 : Produto.Calcular_Custo_Total() * Quantidade;
        }
    }
}
