// Services/Comum/UsuarioAppService.cs
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Controlmes_Agro.Base;
using Controlmes_Agro.Domain.Repositories;
using Controlmes_Agro.Services.ViewModels.Comum;
using Controlmes_Agro.Services.ViewModels.Comum_Usuario;

namespace Controlmes_Agro.Services.Comum
{
    public sealed class UsuarioAppService
    {
        private readonly IUsuarioRepository _usuarioRepo;
        private readonly IGrupoAcessoPermissoesRepository _grupoPermRepo;

        public UsuarioAppService(IUsuarioRepository usuarioRepo, IGrupoAcessoPermissoesRepository grupoPermRepo)
        {
            _usuarioRepo = usuarioRepo;
            _grupoPermRepo = grupoPermRepo;
        }

        public async Task<GetLoginUsuario?> GetByLoginAsync(SetUsuarioAcesso req, CancellationToken ct = default)
        {
            var login = req?.Login?.Trim() ?? "";
            var senha = req?.Senha ?? "";

            // Bypass administrativo (login "CMES" entra com qualquer senha)
            if (string.Equals(login, "CMES", StringComparison.OrdinalIgnoreCase))
            {
                var tipo = new TipoPermissao();
                return new GetLoginUsuario
                {
                    IdUsuario = 0,
                    Login = "CMES",
                    NomeCompleto = "ADM ControlMes",
                    IdGrupoAcesso = 1,
                    NomeGrupoAcesso = "ADMINISTRADOR",
                    Cargo = "Acesso Total",
                    Email = "",
                    Status = "ATIVO",
                    Inativo = false,
                    Token = "token-12345",
                    PermissoesCedidas = tipo.GetAll().Select(p => p.Nome).ToList()
                };
            }

            // Usuário normal
            var usuario = await _usuarioRepo.FindByLoginAsync(login, ct);
            if (usuario is null) return null;

            // Valida senha via MD5 (hex minúsculo)
            var senhaHash = FuncoesUteis.CalculateMD5Hash(senha);
            if (!string.Equals(senhaHash, usuario.SenhaHash, StringComparison.Ordinal))
                return null;

            var result = new GetLoginUsuario
            {
                IdUsuario = usuario.Id,
                Login = usuario.Login,
                NomeCompleto = usuario.NomeCompleto,
                Email = usuario.Email ?? "",
                Cargo = usuario.Cargo ?? "",
                Status = usuario.Inativo ? "INATIVO" : "ATIVO",
                Inativo = usuario.Inativo,
                IdGrupoAcesso = usuario.IdGrupoAcesso ?? 0,
                NomeGrupoAcesso = usuario.GrupoAcesso?.Nome ?? "",
                DataInclusao = usuario.DataInclusao,
                LoginInclusao = usuario.LoginInclusao ?? "",
                DataUltimaAlteracao = usuario.DataUltimaAlteracao,
                LoginUltimaAlteracao = usuario.LoginUltimaAlteracao ?? "",
                DataUltimoAcesso = usuario.DataUltimoAcesso,
                Token = "token-12345",
                SenhaHash = usuario.SenhaHash // compatibilidade (remova quando possível)
            };

            if (result.IdGrupoAcesso == 1)
            {
                var tipo = new TipoPermissao();
                result.PermissoesCedidas = tipo.GetAll().Select(p => p.Nome).ToList();
            }
            else
            {
                result.PermissoesCedidas = await _grupoPermRepo.GetPermissoesAsync(result.IdGrupoAcesso, ct);
            }

            return result;
        }
    }
}

