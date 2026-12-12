using System.ComponentModel.DataAnnotations;

namespace TechToysDominio;

/// <summary>Vínculo entre uma conta e uma empresa. O papel é específico do vínculo.</summary>
public class UsuarioEmpresa
{
    public int Id { get; set; }
    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public int EmpresaId { get; set; }
    public Empresa Empresa { get; set; } = null!;
    [Required, StringLength(20)]
    public string Papel { get; set; } = "funcionario";
    public bool Ativo { get; set; } = true;
    public DateTime DataVinculo { get; set; } = DateTime.UtcNow;
}
