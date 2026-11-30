using ApiTCC.Data;
using ApiTCC.Models;
using API_TCC.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace API_TCC.Controllers
{
    [Authorize]
    [ApiController]
    [Route("[controller]")]
    public class PasseioController : ControllerBase
    {
        private readonly DataContext _context;
        private readonly IConfiguration _configuration;

        public PasseioController(DataContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        private string? CpfLogado => User.FindFirstValue("Cpf");

        private sealed record RegrasCobranca(decimal PrecoPorMinuto, double DistanciaMinimaKm, double FracaoTempoMinimo);

        private RegrasCobranca ObterRegras() => new RegrasCobranca(
            _configuration.GetValue("Passeio:PrecoPorMinuto", 0.80m),
            Math.Max(0.0, _configuration.GetValue("Passeio:DistanciaMinimaKm", 0.5)),
            Math.Clamp(_configuration.GetValue("Passeio:FracaoTempoMinimo", 1.0 / 3.0), 0.0, 1.0));

        private int MinutosParaExpirar => _configuration.GetValue("Passeio:MinutosParaExpirarSolicitacao", 10);

        private bool SolicitacaoExpirada(Passeio passeio) =>
            passeio.StatusPass == StatusPasseio.Solicitado
            && passeio.DataPass < DateTime.Now.AddMinutes(-MinutosParaExpirar);

        private async Task ExpirarSolicitacoesPendentesAsync(IEnumerable<Passeio> passeios)
        {
            bool alterou = false;

            foreach (Passeio p in passeios)
            {
                if (SolicitacaoExpirada(p))
                {
                    p.StatusPass = StatusPasseio.Cancelado;
                    alterou = true;
                }
            }

            if (alterou)
                await _context.SaveChangesAsync();
        }

        [HttpGet("Regras")]
        public IActionResult Regras()
        {
            RegrasCobranca r = ObterRegras();
            return Ok(new
            {
                precoPorMinuto = r.PrecoPorMinuto,
                distanciaMinimaKm = r.DistanciaMinimaKm,
                fracaoTempoMinimo = r.FracaoTempoMinimo
            });
        }

        private IQueryable<Passeio> QueryComIncludes()
        {
            return _context.TB_PASSEIOS
                .Include(p => p.Pet).ThenInclude(pet => pet.Dono)
                .Include(p => p.PetwalkerPerfil).ThenInclude(pw => pw.Usuario)
                .Include(p => p.LocalizacaoPasseio);
        }

        private PasseioDto ParaDto(Passeio p, Dictionary<int, decimal>? valoresPorPasseio = null)
        {
            decimal? valor = null;
            if (valoresPorPasseio != null && valoresPorPasseio.TryGetValue(p.IdPasseio, out decimal v))
                valor = v;
            else
                valor = _context.TB_TRANSACOES
                    .Where(t => t.IdPasseio == p.IdPasseio)
                    .OrderByDescending(t => t.IdTransacao)
                    .Select(t => (decimal?)t.Valor)
                    .FirstOrDefault();

            return new PasseioDto
            {
                IdPasseio = p.IdPasseio,
                DonoCpf = p.CpfDono,
                StatusPass = p.StatusPass,
                DataPass = p.DataPass,
                Duracao = p.Duracao,
                DataInicio = p.DataInicio,
                Valor = valor,
                PetRga = p.Pet.Rga,
                PetNome = p.Pet.Nome,
                DonoNome = p.Pet.Dono?.Nome ?? string.Empty,
                PetwalkerCpf = p.CpfPetwalker,
                PetwalkerNome = p.PetwalkerPerfil?.Usuario?.Nome ?? string.Empty,
                Localizacao = p.LocalizacaoPasseio == null ? null : new LocalizacaoDto
                {
                    Latitude = p.LocalizacaoPasseio.Latitude,
                    Longitude = p.LocalizacaoPasseio.Longitude,
                    Cep = p.LocalizacaoPasseio.Cep,
                    Numero = p.LocalizacaoPasseio.Numero
                }
            };
        }

        [Authorize(Roles = "Dono")]
        [HttpPost("Solicitar")]
        public async Task<IActionResult> Solicitar(SolicitarPasseioDto dto)
        {
            try
            {
                if (CpfLogado == null)
                    return Unauthorized();

                Pet? pet = await _context.TB_PETS.FirstOrDefaultAsync(x => x.Rga == dto.Rga);
                if (pet == null)
                    return NotFound("Pet não encontrado.");

                if (pet.CpfDono != CpfLogado)
                    return Forbid("Esse pet não pertence ao usuário logado.");

                PetwalkerPerfil? petwalker = await _context.TB_PETWALKER_PERFIL
                    .FirstOrDefaultAsync(x => x.Cpf == dto.CpfPetwalker);
                if (petwalker == null)
                    return NotFound("Petwalker não encontrado.");

                if (!petwalker.Disponibilidade)
                    return BadRequest("Esse petwalker não está disponível no momento.");

                var passeio = new Passeio
                {
                    StatusPass = StatusPasseio.Solicitado,
                    CpfDono = CpfLogado,
                    DataPass = DateTime.Now,
                    Duracao = dto.Duracao,
                    Rga = dto.Rga,
                    CpfPetwalker = dto.CpfPetwalker,
                    LocalizacaoPasseio = new LocalizacaoPasseio
                    {
                        Latitude = dto.Latitude,
                        Longitude = dto.Longitude,
                        Cep = dto.Cep,
                        Numero = dto.Numero
                    }
                };

                await _context.TB_PASSEIOS.AddAsync(passeio);
                await _context.SaveChangesAsync();

                Passeio criado = await QueryComIncludes().FirstAsync(x => x.IdPasseio == passeio.IdPasseio);
                return Ok(ParaDto(criado));
            }
            catch (System.Exception ex)
            {
                return BadRequest(ex.Message + " _ " + ex.InnerException);
            }
        }

        [HttpGet("Meus")]
        public async Task<IActionResult> Meus()
        {
            try
            {
                if (CpfLogado == null)
                    return Unauthorized();

                List<Passeio> passeios = await QueryComIncludes()
                    .Where(p => p.Pet.CpfDono == CpfLogado || p.CpfPetwalker == CpfLogado)
                    .OrderByDescending(p => p.DataPass)
                    .ToListAsync();

                await ExpirarSolicitacoesPendentesAsync(passeios);

                var ids = passeios.Select(p => p.IdPasseio).ToList();
                var transacoes = await _context.TB_TRANSACOES
                    .Where(t => ids.Contains(t.IdPasseio))
                    .OrderByDescending(t => t.IdTransacao)
                    .ToListAsync();

                var valoresPorPasseio = transacoes
                    .GroupBy(t => t.IdPasseio)
                    .ToDictionary(g => g.Key, g => g.First().Valor);

                return Ok(passeios.Select(p => ParaDto(p, valoresPorPasseio)));
            }
            catch (System.Exception ex)
            {
                return BadRequest(ex.Message + " _ " + ex.InnerException);
            }
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetPorId(int id)
        {
            try
            {
                if (CpfLogado == null)
                    return Unauthorized();

                Passeio? passeio = await QueryComIncludes().FirstOrDefaultAsync(p => p.IdPasseio == id);
                if (passeio == null)
                    return NotFound("Passeio não encontrado.");

                if (passeio.Pet.CpfDono != CpfLogado && passeio.CpfPetwalker != CpfLogado)
                    return Forbid();

                await ExpirarSolicitacoesPendentesAsync(new[] { passeio });

                return Ok(ParaDto(passeio));
            }
            catch (System.Exception ex)
            {
                return BadRequest(ex.Message + " _ " + ex.InnerException);
            }
        }

        [Authorize(Roles = "Petwalker")]
        [HttpPut("{id}/Aceitar")]
        public async Task<IActionResult> Aceitar(int id)
        {
            Passeio? passeio = await _context.TB_PASSEIOS.FirstOrDefaultAsync(p => p.IdPasseio == id);
            if (passeio == null) return NotFound("Passeio não encontrado.");
            if (passeio.CpfPetwalker != CpfLogado) return Forbid();

            if (SolicitacaoExpirada(passeio))
            {
                passeio.StatusPass = StatusPasseio.Cancelado;
                await _context.SaveChangesAsync();
                return BadRequest("Essa solicitação expirou porque não foi aceita a tempo.");
            }

            if (passeio.StatusPass != StatusPasseio.Solicitado)
                return BadRequest($"Não é possível aceitar um passeio no status '{passeio.StatusPass}'.");

            passeio.StatusPass = StatusPasseio.Aceito;
            await _context.SaveChangesAsync();
            return Ok(passeio.StatusPass);
        }

        [Authorize(Roles = "Petwalker")]
        [HttpPut("{id}/Recusar")]
        public async Task<IActionResult> Recusar(int id)
        {
            Passeio? passeio = await _context.TB_PASSEIOS.FirstOrDefaultAsync(p => p.IdPasseio == id);
            if (passeio == null) return NotFound("Passeio não encontrado.");
            if (passeio.CpfPetwalker != CpfLogado) return Forbid();
            if (passeio.StatusPass != StatusPasseio.Solicitado)
                return BadRequest($"Não é possível recusar um passeio no status '{passeio.StatusPass}'.");

            passeio.StatusPass = StatusPasseio.Recusado;
            await _context.SaveChangesAsync();
            return Ok(passeio.StatusPass);
        }

        [Authorize(Roles = "Petwalker")]
        [HttpPut("{id}/Iniciar")]
        public async Task<IActionResult> Iniciar(int id)
        {
            Passeio? passeio = await _context.TB_PASSEIOS.FirstOrDefaultAsync(p => p.IdPasseio == id);
            if (passeio == null) return NotFound("Passeio não encontrado.");
            if (passeio.CpfPetwalker != CpfLogado) return Forbid();
            if (passeio.StatusPass != StatusPasseio.Aceito)
                return BadRequest($"Não é possível iniciar um passeio no status '{passeio.StatusPass}'.");

            passeio.StatusPass = StatusPasseio.EmAndamento;
            passeio.DataInicio = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return Ok(passeio.StatusPass);
        }

        [Authorize(Roles = "Petwalker")]
        [HttpPut("{id}/Finalizar")]
        public async Task<IActionResult> Finalizar(
            int id,
            [FromQuery] decimal? valor = null,
            [FromQuery] double distanciaKm = 0,
            [FromQuery] string? metodoPagamento = null)
        {
            try
            {
                Passeio? passeio = await _context.TB_PASSEIOS.FirstOrDefaultAsync(p => p.IdPasseio == id);
                if (passeio == null) return NotFound("Passeio não encontrado.");
                if (passeio.CpfPetwalker != CpfLogado) return Forbid();
                if (passeio.StatusPass != StatusPasseio.EmAndamento)
                    return BadRequest($"Não é possível finalizar um passeio no status '{passeio.StatusPass}'.");

                RegrasCobranca regras = ObterRegras();
                decimal precoPorMinuto = regras.PrecoPorMinuto;
                double duracaoContratada = Math.Max(1, passeio.Duracao);
                double minimoMinutos = duracaoContratada * regras.FracaoTempoMinimo;

                DateTime agoraUtc = DateTime.UtcNow;
                DateTime inicioUtc = passeio.DataInicio.HasValue
                    ? (passeio.DataInicio.Value.Kind == DateTimeKind.Utc
                        ? passeio.DataInicio.Value
                        : passeio.DataInicio.Value.ToUniversalTime())
                    : agoraUtc;

                double minutosDecorridos = Math.Max(0, (agoraUtc - inicioUtc).TotalMinutes);
                double minutosCobraveis = Math.Min(minutosDecorridos, duracaoContratada);

                bool cumpriuTempoMinimo = minutosCobraveis >= minimoMinutos;
                bool cumpriuDistanciaMinima = distanciaKm >= regras.DistanciaMinimaKm;

                decimal valorFinal = (cumpriuTempoMinimo && cumpriuDistanciaMinima)
                    ? Math.Round((decimal)minutosCobraveis * precoPorMinuto, 2)
                    : 0.00m;

                if (valor.HasValue && valor.Value == 0m)
                    valorFinal = 0.00m;

                passeio.StatusPass = StatusPasseio.Finalizado;

                await _context.TB_TRANSACOES.AddAsync(new Transacao
                {
                    MtdPgmt = string.IsNullOrWhiteSpace(metodoPagamento) ? "Cartao" : metodoPagamento,
                    StatusPgmt = "Pago",
                    Valor = valorFinal,
                    DataPgmt = DateOnly.FromDateTime(DateTime.Now),
                    IdPasseio = passeio.IdPasseio
                });

                await _context.SaveChangesAsync();
                return Ok(passeio.StatusPass);
            }
            catch (System.Exception ex)
            {
                return BadRequest(ex.Message + " _ " + ex.InnerException);
            }
        }

        [Authorize]
        [HttpPut("{id}/Cancelar")]
        public async Task<IActionResult> Cancelar(int id)
        {
            Passeio? passeio = await _context.TB_PASSEIOS
                .Include(p => p.Pet)
                .FirstOrDefaultAsync(p => p.IdPasseio == id);

            if (passeio == null) return NotFound("Passeio não encontrado.");

            bool ehDono = passeio.Pet.CpfDono == CpfLogado;
            bool ehPetwalker = passeio.CpfPetwalker == CpfLogado;

            if (!ehDono && !ehPetwalker) return Forbid();

            bool podeCancelar = ehDono
                ? (passeio.StatusPass == StatusPasseio.Solicitado || passeio.StatusPass == StatusPasseio.Aceito)
                : passeio.StatusPass == StatusPasseio.Aceito;

            if (!podeCancelar)
                return BadRequest($"Não é possível cancelar um passeio no status '{passeio.StatusPass}'.");

            passeio.StatusPass = StatusPasseio.Cancelado;
            await _context.SaveChangesAsync();
            return Ok(passeio.StatusPass);
        }
    }
}