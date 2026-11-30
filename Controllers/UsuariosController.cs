using API_TCC.DTOs;
using ApiTCC.Data;
using ApiTCC.DTOs;
using ApiTCC.Models;
using ApiTCC.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace ApiTCC.Controllers
{
    [Authorize]
    [ApiController]
    [Route("[controller]")]
    public class UsuariosController : ControllerBase
    {
        private readonly DataContext _context;
        public readonly IConfiguration _configuration;
        private readonly EmailService _emailService;

        public UsuariosController(DataContext context, IConfiguration configuration, EmailService emailService)
        {
            _context = context;
            _configuration = configuration;
            _emailService = emailService;
        }

        private async Task<bool> EmailExistente(string email)
        {
            return await _context.TB_USUARIOS.AnyAsync(x => x.Email.ToLower() == email.ToLower());
        }

        private async Task<bool> CpfExistente(string cpf)
        {
            return await _context.TB_USUARIOS.AnyAsync(x => x.Cpf == cpf);
        }

        private async Task<bool> TelefoneExistente(string telefone)
        {
            return await _context.TB_USUARIOS.AnyAsync(x => x.Telefone == telefone);
        }

        private static List<Claim> ObterRoleClaims(Usuario usuario)
        {
            var roles = new List<Claim>();

            if (usuario.TipoUsuario == "Dono")
                roles.Add(new Claim(ClaimTypes.Role, "Dono"));

            if (usuario.TipoUsuario == "Petwalker")
                roles.Add(new Claim(ClaimTypes.Role, "Petwalker"));

            return roles;
        }

        private string CriarToken(Usuario usuario, Guid sessaoId)
        {
            List<Claim> claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
                new Claim(ClaimTypes.Name, usuario.Nome),
                new Claim("Cpf", usuario.Cpf),
                new Claim("sid", sessaoId.ToString())
            };
            claims.AddRange(ObterRoleClaims(usuario));
            SymmetricSecurityKey key = new SymmetricSecurityKey(Encoding.UTF8
                .GetBytes(_configuration.GetSection("ConfiguracaoToken:Chave").Value));
            SigningCredentials creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha512Signature);
            SecurityTokenDescriptor tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(claims),
                Expires = DateTime.Now.AddDays(1),
                SigningCredentials = creds
            };
            JwtSecurityTokenHandler tokenHandler = new JwtSecurityTokenHandler();
            SecurityToken token = tokenHandler.CreateToken(tokenDescriptor);
            return tokenHandler.WriteToken(token);
        }

        [AllowAnonymous]
        [HttpGet("VerificarEmail")]
        public async Task<IActionResult> VerificarEmail(string email)
        {
            bool existe = await EmailExistente(email);
            return Ok(existe);
        }

        [AllowAnonymous]
        [HttpGet("VerificarCpf")]
        public async Task<IActionResult> VerificarCpf(string cpf)
        {
            bool existe = await CpfExistente(cpf);
            return Ok(existe);
        }

        [AllowAnonymous]
        [HttpGet("VerificarTelefone")]
        public async Task<IActionResult> VerificarTelefone(string telefone)
        {
            return Ok(await TelefoneExistente(telefone));
        }

        [AllowAnonymous]
        [HttpPost("Registrar")]
        public async Task<IActionResult> RegistrarUsuario(Usuario user)
        {
            try
            {
                if (!ValidadorCpf.EhValido(user.Cpf))
                    throw new System.Exception("CPF inválido");

                if (user.TipoUsuario != "Dono" && user.TipoUsuario != "Petwalker")
                    throw new System.Exception("TipoUsuario deve ser 'Dono' ou 'Petwalker'.");

                if (await CpfExistente(user.Cpf))
                    throw new System.Exception("CPF já cadastrado");

                if (await EmailExistente(user.Email))
                    throw new System.Exception("E-mail já cadastrado");

                if (await TelefoneExistente(user.Telefone))
                    throw new System.Exception("Telefone já cadastrado");

                Criptografia.CriarPasswordHash(user.PasswordString, out byte[] hash, out byte[] salt);
                user.PasswordString = string.Empty;
                user.PasswordHash = hash;
                user.PasswordSalt = salt;

                if (user.TipoUsuario == "Petwalker")
                {
                    user.PetwalkerPerfil ??= new PetwalkerPerfil();
                    user.PetwalkerPerfil.Cpf = user.Cpf;

                    if (string.IsNullOrWhiteSpace(user.PetwalkerPerfil.AreaAtendimento))
                        user.PetwalkerPerfil.AreaAtendimento = user.Cep;
                }
                else
                {
                    user.PetwalkerPerfil = null;
                }

                await _context.TB_USUARIOS.AddAsync(user);
                await _context.SaveChangesAsync();

                return Ok(user.Id);
            }
            catch (System.Exception ex)
            {
                return BadRequest(ex.Message + " _ " + ex.InnerException);
            }
        }

        [AllowAnonymous]
        [HttpPost("Autenticar")]
        public async Task<IActionResult> AutenticarUsuario(Usuario credenciais)
        {
            try
            {
                Usuario? usuario = await _context.TB_USUARIOS
                    .Include(x => x.PetwalkerPerfil)
                    .FirstOrDefaultAsync(x => x.Cpf == credenciais.Cpf);

                if (usuario == null)
                    throw new System.Exception("Usuário ou senha incorretos");
                else if (!Criptografia.VerificarPasswordHash(credenciais.PasswordString, usuario.PasswordHash, usuario.PasswordSalt))
                    throw new System.Exception("Usuário ou senha incorretos");
                else
                {
                    var sessao = new SessaoUsuario
                    {
                        Id = Guid.NewGuid(),
                        CpfUsuario = usuario.Cpf,
                        RefreshTokenHash = SessaoHelper.Hash(SessaoHelper.GerarRefreshToken()),
                        NomeDispositivo = string.IsNullOrWhiteSpace(credenciais.NomeDispositivo)
                            ? "Dispositivo desconhecido"
                            : credenciais.NomeDispositivo,
                        EnderecoIp = HttpContext.Connection.RemoteIpAddress?.ToString(),
                        DataCriacao = DateTime.UtcNow,
                        UltimoAcesso = DateTime.UtcNow,
                        DataExpiracao = DateTime.UtcNow.AddDays(1)
                    };

                    _context.TB_SESSOES_USUARIO.Add(sessao);
                    await _context.SaveChangesAsync();

                    usuario.PasswordString = string.Empty;
                    usuario.PasswordHash = null;
                    usuario.PasswordSalt = null;
                    usuario.Token = CriarToken(usuario, sessao.Id);

                    return Ok(usuario);
                }
            }
            catch (System.Exception ex)
            {
                return BadRequest(ex.Message + " _ " + ex.InnerException);
            }
        }

        [HttpPut]
        public async Task<IActionResult> AtualizarUsuario(AtualizarUsuarioDto dto)
        {
            try
            {
                string? cpfLogado = User.FindFirstValue("Cpf");
                if (cpfLogado == null)
                    return Unauthorized();

                Usuario? usuario = await _context.TB_USUARIOS
                    .FirstOrDefaultAsync(u => u.Cpf == cpfLogado);

                if (usuario == null)
                    return NotFound("Usuário não encontrado.");

                bool telefoneDeOutroUsuario = await _context.TB_USUARIOS
                    .AnyAsync(u => u.Telefone == dto.Telefone && u.Cpf != cpfLogado);
                if (telefoneDeOutroUsuario)
                    return BadRequest("Esse telefone já está em uso por outro usuário.");

                usuario.Nome = dto.Nome;
                usuario.Telefone = dto.Telefone;
                usuario.Cep = dto.Cep;
                usuario.Genero = dto.Genero ?? usuario.Genero;
                usuario.Foto = dto.Foto ?? usuario.Foto;

                await _context.SaveChangesAsync();

                return Ok(new UsuarioDto
                {
                    Id = usuario.Id,
                    Nome = usuario.Nome,
                    Cpf = usuario.Cpf,
                    Email = usuario.Email,
                    Telefone = usuario.Telefone,
                    Cep = usuario.Cep
                });
            }
            catch (System.Exception ex)
            {
                return BadRequest(ex.Message + " _ " + ex.InnerException);
            }
        }

        [AllowAnonymous]
        [HttpGet("GetAll")]
        public async Task<IActionResult> GetUsuarios()
        {
            try
            {
                List<UsuarioDto> usuarios = await _context.TB_USUARIOS
                    .Select(u => new UsuarioDto
                    {
                        Id = u.Id,
                        Cpf = u.Cpf,
                        Nome = u.Nome,
                        Cep = u.Cep,
                        Email = u.Email,
                        TipoUsuario = u.TipoUsuario,
                        StatusUser = u.StatusUser,
                        Telefone = u.Telefone,
                        Genero = u.Genero,
                        Foto = u.Foto,
                        UltimoLogin = u.UltimoLogin,
                        DataCadastro = u.DataCadastro,
                        Pets = u.Pets.Select(p => new PetDto
                        {
                            Rga = p.Rga,
                            Nome = p.Nome,
                            Especie = p.Especie,
                            Raca = p.Raca,
                            Descricao = p.Descricao,
                            Peso = p.Peso,
                            Porte = p.Porte,
                            Sexo = p.Sexo,
                            CpfDono = p.CpfDono
                        }).ToList()
                    })
                    .ToListAsync();

                return Ok(usuarios);
            }
            catch (System.Exception ex)
            {
                return BadRequest(ex.Message + " _ " + ex.InnerException);
            }
        }

        [AllowAnonymous]
        [HttpPost("EsqueciSenha")]
        public async Task<IActionResult> EsqueciSenha(EsqueciSenhaDto dto)
        {
            try
            {
                Usuario? usuario = await _context.TB_USUARIOS
                    .FirstOrDefaultAsync(x => x.Email.ToLower() == dto.Email.ToLower());

                if (usuario == null)
                    return Ok();

                string codigo = new Random().Next(100000, 999999).ToString();

                var recuperacao = new CodigoRecuperacao
                {
                    Email = dto.Email,
                    Codigo = codigo,
                    DataExpiracao = DateTime.Now.AddMinutes(15),
                    Usado = false
                };

                await _context.TB_CODIGOS_RECUPERACAO.AddAsync(recuperacao);
                await _context.SaveChangesAsync();

                await _emailService.EnviarCodigoAsync(dto.Email, codigo);

                return Ok();
            }
            catch (System.Exception ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [AllowAnonymous]
        [HttpPost("RedefinirSenha")]
        public async Task<IActionResult> RedefinirSenha(RedefinirSenhaDto dto)
        {
            try
            {
                var recuperacao = await _context.TB_CODIGOS_RECUPERACAO
                    .Where(c => c.Email.ToLower() == dto.Email.ToLower()
                             && c.Codigo == dto.Codigo
                             && !c.Usado
                             && c.DataExpiracao > DateTime.Now)
                    .OrderByDescending(c => c.Id)
                    .FirstOrDefaultAsync();

                if (recuperacao == null)
                    throw new System.Exception("Código inválido ou expirado");

                Usuario? usuario = await _context.TB_USUARIOS
                    .FirstOrDefaultAsync(x => x.Email.ToLower() == dto.Email.ToLower());

                if (usuario == null)
                    throw new System.Exception("Usuário não encontrado");

                Criptografia.CriarPasswordHash(dto.NovaSenha, out byte[] hash, out byte[] salt);
                usuario.PasswordHash = hash;
                usuario.PasswordSalt = salt;

                recuperacao.Usado = true;

                await _context.SaveChangesAsync();

                return Ok();
            }
            catch (System.Exception ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpDelete]
        public async Task<IActionResult> ExcluirUsuario()
        {
            try
            {
                string? cpfLogado = User.FindFirstValue("Cpf");
                if (cpfLogado == null)
                    return Unauthorized();

                string cpfLimpo = cpfLogado.Trim();

                var usuario = await _context.TB_USUARIOS
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Cpf.Trim() == cpfLimpo);

                if (usuario == null)
                    return NotFound("Usuário não encontrado.");

                // 1. Reúne todos os IDs de passeios e avaliações ligados ao Dono (via Pets) ou ao Petwalker
                var idsPasseiosPets = await _context.TB_USUARIOS
                    .Where(u => u.Cpf.Trim() == cpfLimpo)
                    .SelectMany(u => u.Pets)
                    .SelectMany(p => p.Passeios)
                    .Select(pa => pa.IdPasseio)
                    .ToListAsync();

                var idsPasseiosWalker = await _context.TB_PETWALKER_PERFIL
                    .Where(pw => pw.Cpf.Trim() == cpfLimpo)
                    .SelectMany(pw => pw.Passeios)
                    .Select(pa => pa.IdPasseio)
                    .ToListAsync();

                var idsPasseios = idsPasseiosPets
                    .Concat(idsPasseiosWalker)
                    .Distinct()
                    .ToList();

                var idsAvaliacoesPets = await _context.TB_USUARIOS
                    .Where(u => u.Cpf.Trim() == cpfLimpo)
                    .SelectMany(u => u.Pets)
                    .SelectMany(p => p.Avaliacoes)
                    .Select(a => a.Id)
                    .ToListAsync();

                var idsAvaliacoesWalker = await _context.TB_PETWALKER_PERFIL
                    .Where(pw => pw.Cpf.Trim() == cpfLimpo)
                    .SelectMany(pw => pw.Avaliacoes)
                    .Select(a => a.Id)
                    .ToListAsync();

                var idsAvaliacoes = idsAvaliacoesPets
                    .Concat(idsAvaliacoesWalker)
                    .Distinct()
                    .ToList();

                // 2. Remove avaliações
                if (idsAvaliacoes.Any() || idsPasseios.Any())
                {
                    await _context.TB_AVALIACOES
                        .Where(a => idsAvaliacoes.Contains(a.Id) || idsPasseios.Contains(a.IdPasseio))
                        .ExecuteDeleteAsync();
                }

                // 3. Remove transações e passeios
                if (idsPasseios.Any())
                {
                    await _context.TB_TRANSACOES
                        .Where(t => idsPasseios.Contains(t.IdPasseio))
                        .ExecuteDeleteAsync();

                    await _context.TB_PASSEIOS
                        .Where(pa => idsPasseios.Contains(pa.IdPasseio))
                        .ExecuteDeleteAsync();
                }

                // 4. Remove pets (se Dono) e perfil (se Petwalker)
                await _context.TB_PETS
                    .Where(p => p.CpfDono.Trim() == cpfLimpo)
                    .ExecuteDeleteAsync();

                await _context.TB_PETWALKER_PERFIL
                    .Where(pw => pw.Cpf.Trim() == cpfLimpo)
                    .ExecuteDeleteAsync();

                // 5. Remove sessões e códigos de recuperação de senha
                await _context.TB_SESSOES_USUARIO
                    .Where(s => s.CpfUsuario.Trim() == cpfLimpo)
                    .ExecuteDeleteAsync();

                await _context.TB_CODIGOS_RECUPERACAO
                    .Where(c => c.Email.ToLower() == usuario.Email.ToLower())
                    .ExecuteDeleteAsync();

                // 6. Remove o usuário
                await _context.TB_USUARIOS
                    .Where(u => u.Cpf.Trim() == cpfLimpo)
                    .ExecuteDeleteAsync();

                return NoContent();
            }
            catch (System.Exception ex)
            {
                return BadRequest("Não foi possível excluir a conta: " + (ex.InnerException?.Message ?? ex.Message));
            }
        }
    }
}