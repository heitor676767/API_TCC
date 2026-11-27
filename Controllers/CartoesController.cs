using ApiTCC.Data;
using ApiTCC.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace ApiTCC.Controllers
{
    [Authorize]
    [ApiController]
    [Route("[controller]")]
    public class CartoesController:ControllerBase
    {
        private readonly DataContext _context;

        public CartoesController(DataContext context) => _context = context;

        private string? Cpf => User.FindFirstValue("Cpf");

        [HttpGet]
        public async Task<IActionResult> Listar()
        {
            var cartoes = await _context.TB_CARTOES_USUARIO
                .Where(c => c.CpfUsuario == Cpf && c.Ativo)
                .OrderByDescending(c => c.DataCriacao)
                .Select(c => new
                {
                    c.Id,
                    c.Bandeira,
                    c.Tipo,
                    c.UltimosDigitos,
                    c.NomeTitular,
                    c.Validade
                })
                .ToListAsync();

            return Ok(cartoes);
        }

        [HttpPost]
        public async Task<IActionResult> Adicionar([FromBody] NovoCartaoRequest dto)
        {
            if (string.IsNullOrWhiteSpace(Cpf)) return Unauthorized();

            string apenasNumeros = new string(dto.NumeroCartao.Where(char.IsDigit).ToArray());
            if (apenasNumeros.Length < 13)
                return BadRequest("Número de cartão inválido.");

            var cartao = new CartaoUsuario
            {
                Id = Guid.NewGuid(),
                CpfUsuario = Cpf,
                Bandeira = IdentificarBandeira(apenasNumeros),
                Tipo = dto.Tipo,
                UltimosDigitos = apenasNumeros[^4..],
                NomeTitular = dto.NomeTitular.ToUpperInvariant(),
                Validade = dto.Validade,
                DataCriacao = DateTime.UtcNow,
                Ativo = true
            };

            _context.TB_CARTOES_USUARIO.Add(cartao);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                cartao.Id,
                cartao.Bandeira,
                cartao.Tipo,
                cartao.UltimosDigitos,
                cartao.NomeTitular,
                cartao.Validade
            });
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Remover(Guid id)
        {
            var cartao = await _context.TB_CARTOES_USUARIO
                .FirstOrDefaultAsync(c => c.Id == id && c.CpfUsuario == Cpf && c.Ativo);

            if (cartao is null) return NotFound();

            cartao.Ativo = false;
            await _context.SaveChangesAsync();
            return NoContent();
        }

        private static string IdentificarBandeira(string numero)
        {
            if (numero.StartsWith("4")) return "Visa";
            if (numero.StartsWith("5") || numero.StartsWith("2")) return "Mastercard";
            if (numero.StartsWith("34") || numero.StartsWith("37")) return "Amex";
            return "Elo";
        }
    }

    public record NovoCartaoRequest(
        string NumeroCartao,
        string NomeTitular,
        string Validade,
        string Cvv,
        string Tipo
    );
}

