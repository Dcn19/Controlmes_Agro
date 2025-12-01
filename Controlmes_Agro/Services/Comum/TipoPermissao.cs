// Services/Comum/TipoPermissao.cs
using System.Collections.Generic;

namespace Controlmes_Agro.Services.Comum
{
    public class TipoPermissao
    {
        public string Nome { get; set; } = "";

        public List<TipoPermissao> GetAll()
        {
            var list = new List<TipoPermissao>
            {
                new() { Nome = "racao.automacao.dosadores.ver" },
                new() { Nome = "racao.automacao.dosadores.cadastrar" },
                new() { Nome = "racao.automacao.dosadores.editar" },
                new() { Nome = "racao.automacao.dosadores.excluir" },

                new() { Nome = "racao.automacao.parametros.cadastrar" },

                new() { Nome = "racao.cadastros.clientes.ver" },
                new() { Nome = "racao.cadastros.clientes.cadastrar" },
                new() { Nome = "racao.cadastros.clientes.editar" },
                new() { Nome = "racao.cadastros.clientes.excluir" },

                new() { Nome = "racao.cadastros.materiais.ver" },
                new() { Nome = "racao.cadastros.materiais.cadastrar" },
                new() { Nome = "racao.cadastros.materiais.editar" },
                new() { Nome = "racao.cadastros.materiais.excluir" },

                new() { Nome = "racao.cadastros.motoristas.ver" },
                new() { Nome = "racao.cadastros.motoristas.cadastrar" },
                new() { Nome = "racao.cadastros.motoristas.editar" },
                new() { Nome = "racao.cadastros.motoristas.excluir" },

                new() { Nome = "racao.cadastros.veiculos.ver" },
                new() { Nome = "racao.cadastros.veiculos.cadastrar" },
                new() { Nome = "racao.cadastros.veiculos.editar" },
                new() { Nome = "racao.cadastros.veiculos.excluir" },

                new() { Nome = "racao.pedidos.ver" },
                new() { Nome = "racao.pedidos.cadastrar" },
                new() { Nome = "racao.pedidos.editar" },
                new() { Nome = "racao.pedidos.cancelar" },

                new() { Nome = "racao.ordens.ver" },
                new() { Nome = "racao.ordens.cadastrar" },
                new() { Nome = "racao.ordens.editar" },
                new() { Nome = "racao.ordens.cancelar" },

                new() { Nome = "racao.ordens-expedicao.ver" },
                new() { Nome = "racao.ordens-expedicao.cadastrar" },
                new() { Nome = "racao.ordens-expedicao.editar" },
                new() { Nome = "racao.ordens-expedicao.cancelar" },

                new() { Nome = "racao.relatorios.consumo-materias.ver" },
                new() { Nome = "racao.relatorios.estoque-produtos.ver" },
                new() { Nome = "racao.relatorios.dosagem-manual.ver" },
                new() { Nome = "racao.relatorios.historico.ver" },

                new() { Nome = "racao.relatorios.sintese-parada.ver" },
                new() { Nome = "racao.relatorios.sintese-parada.editar" },

                new() { Nome = "comum.configuracoes.parametrizacoes.empresa.ver" },
                new() { Nome = "comum.configuracoes.parametrizacoes.empresa.editar" },

                new() { Nome = "comum.configuracoes.parametrizacoes.grupos-acesso.ver" },
                new() { Nome = "comum.configuracoes.parametrizacoes.grupos-acesso.criar" },
                new() { Nome = "comum.configuracoes.parametrizacoes.grupos-acesso.editar" },

                new() { Nome = "comum.configuracoes.log.ver" },

                new() { Nome = "comum.configuracoes.usuarios.ver" },
                new() { Nome = "comum.configuracoes.usuarios.cadastrar" },
                new() { Nome = "comum.configuracoes.usuarios.editar" },

                new() { Nome = "historiador.automacao" },
                new() { Nome = "historiador.relatorios" }
            };

            return list;
        }
    }
}
