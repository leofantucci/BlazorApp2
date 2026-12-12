using System;
using System.ComponentModel.DataAnnotations;

namespace TechToysDominio
{
    public class Empresa
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "O nome é obrigatório.")]
        [StringLength(100)]
        public string Nome { get; set; } = string.Empty;

        [StringLength(20)]
        public string CNPJ { get; set; } = string.Empty;

        [StringLength(14)]
        public string CPF { get; set; } = string.Empty;

        [StringLength(100)]
        public string Nome_Fantasia { get; set; } = string.Empty;

        [EmailAddress(ErrorMessage = "E-mail inválido.")]
        [StringLength(150)]
        public string Email { get; set; } = string.Empty;

        [StringLength(20)]
        public string Telefone { get; set; } = string.Empty;

        [StringLength(250)]
        public string Endereco { get; set; } = string.Empty;

        public TipoEmpresa Tipo { get; set; }

        public DateTime DataCadastro { get; set; } = DateTime.UtcNow;

        public bool Ativo { get; set; } = true;
    }

    public enum TipoEmpresa
    {
        PessoaFisica = 1,
        PessoaJuridica = 2
    }
}