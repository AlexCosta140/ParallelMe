using System.Buffers.Binary;
using System.ComponentModel.DataAnnotations;
using apiParallelMe.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.Abstractions.IA;
using ParallelMe.Application.DTOs.IA;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}")]
public sealed class ConversasVidaController(IConversasVida conversas) : ControllerBase
{
    [HttpGet("conversas")]
    public async Task<IActionResult> Listar(Guid vidaId, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default, bool somenteFavoritas = false, Guid? pastaId = null, bool? arquivadas = null)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var itens = await conversas.ListarAsync(usuario, vidaId, pagina, ct, somenteFavoritas, pastaId, arquivadas);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpGet("conversas/pastas")]
    public async Task<IActionResult> ListarPastas(Guid vidaId, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var pastas = await conversas.ListarPastasAsync(usuario, vidaId, pagina, ct);
        return pastas is null ? NotFound() : Ok(pastas);
    }

    [HttpPost("conversas/pastas")]
    public async Task<IActionResult> CriarPasta(Guid vidaId, NomePastaConversaRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var (resultado, id) = await conversas.GravarPastaAsync(usuario, vidaId, null, dados.Nome, ct);
        return resultado == OperacaoConversa.Sucesso
            ? CreatedAtAction(nameof(Listar), new { vidaId, pastaId = id }, new PastaConversa(id, dados.Nome.Trim()))
            : Responder(resultado);
    }

    [HttpPut("conversas/pastas/{pastaId:guid}")]
    public async Task<IActionResult> RenomearPasta(Guid vidaId, Guid pastaId, NomePastaConversaRequest dados, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder((await conversas.GravarPastaAsync(usuario, vidaId, pastaId, dados.Nome, ct)).Resultado)
            : Unauthorized();

    [HttpDelete("conversas/pastas/{pastaId:guid}")]
    public async Task<IActionResult> ExcluirPasta(Guid vidaId, Guid pastaId, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await conversas.ExcluirPastaAsync(usuario, vidaId, pastaId, ct))
            : Unauthorized();

    [HttpPut("conversas/{conversaId:guid}/pasta")]
    public async Task<IActionResult> MoverParaPasta(Guid vidaId, Guid conversaId, Guid? compartilhamentoId,
        MoverConversaRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.PastaId == Guid.Empty)
            return BadRequest(new { codigo = "CONVERSA_PASTA_OBRIGATORIA" });

        return Responder(await conversas.MoverParaPastaAsync(usuario, vidaId, conversaId, compartilhamentoId, dados.PastaId, ct));
    }

    [HttpDelete("conversas/{conversaId:guid}/pasta")]
    public async Task<IActionResult> RemoverDaPasta(Guid vidaId, Guid conversaId, Guid? compartilhamentoId, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await conversas.MoverParaPastaAsync(usuario, vidaId, conversaId, compartilhamentoId, null, ct))
            : Unauthorized();

    [HttpPost("conversas")]
    public async Task<IActionResult> Criar(Guid vidaId, TituloConversaRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var (resultado, id) = await conversas.CriarAsync(usuario, vidaId, dados.Titulo, ct);
        return resultado == OperacaoConversa.Sucesso
            ? CreatedAtAction(nameof(Mensagens), new { vidaId, conversaId = id }, new { conversaId = id })
            : Responder(resultado);
    }

    [HttpGet("conversas/{conversaId:guid}/mensagens")]
    public async Task<IActionResult> Mensagens(Guid vidaId, Guid conversaId, Guid? compartilhamentoId,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default, bool maisRecentes = false,
        [Range(typeof(long), "1", "9223372036854775807")] long? antesDe = null, bool informarSimulacao = false)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var itens = await conversas.MensagensAsync(usuario, vidaId, conversaId, compartilhamentoId, pagina, ct,
            maisRecentes, antesDe);
        if (itens is null)
            return NotFound();

        if (!informarSimulacao)
            return Ok(itens);

        var simulacao = Simulacao;
        return Ok(new
        {
            Mensagens = itens,
            SimulacaoHabilitada = simulacao.Habilitada,
            simulacao.DemonstracaoPublica,
            ModoGeracao = ObterModoGeracao(simulacao)
        });
    }

    [HttpGet("conversas/{conversaId:guid}/anexos")]
    public async Task<IActionResult> ListarAnexos(Guid vidaId, Guid conversaId,
        [RegularExpression("imagem|pdf")] string? formato,
        [StringLength(120)] string? nome,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var usuario)) return Unauthorized();
        var termo = string.IsNullOrWhiteSpace(nome) ? null : nome.Trim();
        var anexos = await conversas.ListarAnexosAsync(usuario, vidaId, conversaId, formato, termo, pagina, ct);
        return anexos is null ? NotFound() : Ok(anexos);
    }

    [HttpGet("conversas/{conversaId:guid}/mensagens/{mensagemId:guid}/anexo")]
    public async Task<IActionResult> BaixarAnexo(Guid vidaId, Guid conversaId, Guid mensagemId, CancellationToken ct)
    {
        if (!Identificar(out var usuario)) return Unauthorized();
        var anexo = await conversas.BaixarAnexoAsync(usuario, vidaId, conversaId, mensagemId, ct);
        return anexo is null ? NotFound() : File(anexo.Conteudo, "application/octet-stream", anexo.Nome);
    }

    [HttpGet("conversas/{conversaId:guid}/mensagens/{mensagemId:guid}/anexo/texto")]
    [EnableRateLimiting("GeracaoConversa")]
    public async Task<IActionResult> ObterTextoAnexo(Guid vidaId, Guid conversaId, Guid mensagemId,
        CancellationToken ct)
    {
        if (!Identificar(out var usuario)) return Unauthorized();
        if (!SimulacaoHabilitada())
            return StatusCode(503, new { codigo = "IA_SIMULACAO_LOCAL_DESATIVADA" });

        var anexo = await conversas.BaixarAnexoAsync(usuario, vidaId, conversaId, mensagemId, ct);
        if (anexo is null) return NotFound();
        var resultado = TextoPdfSimulacao.Extrair(anexo.Conteudo, ct);
        return resultado is null
            ? UnprocessableEntity(new { codigo = "CONVERSA_PDF_TEXTO_INDISPONIVEL" })
            : Ok(resultado);
    }

    [HttpGet("conversas/{conversaId:guid}/resumo")]
    public async Task<IActionResult> Resumir(Guid vidaId, Guid conversaId, Guid? compartilhamentoId, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var resumo = await conversas.ResumirAsync(usuario, vidaId, conversaId, compartilhamentoId, ct);
        return resumo is null ? NotFound() : Ok(resumo);
    }

    [HttpPost("conversas/{conversaId:guid}/mensagens")]
    [RequestSizeLimit(1_500_000)]
    [EnableRateLimiting("GeracaoConversa")]
    public async Task<IActionResult> Enviar(Guid vidaId, Guid conversaId, EnviarMensagemConversaRequest dados,
        [FromServices] IGeracaoConversas geracao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.OperacaoId == Guid.Empty)
            return BadRequest(new { codigo = "CONVERSA_OPERACAO_OBRIGATORIA" });
        if (ValidarModoGeracao(dados.SomenteSimulacao, dados.ModoGeracao) is { } rejeicao)
            return rejeicao;

        if (dados.AnexoSimulacao is { } anexo)
        {
            if (!dados.SomenteSimulacao)
                return BadRequest(new { codigo = "CONVERSA_ANEXO_APENAS_SIMULACAO" });
            var formato = FormatoAnexo(anexo);
            var dimensoes = DimensoesImagem(anexo, formato);
            if (formato is null || (formato != "PDF" && dimensoes is null))
                return BadRequest(new { codigo = "CONVERSA_ANEXO_INVALIDO" });
            var texto = dados.Mensagem.Trim();
            if (texto.Length > 3900)
                return BadRequest(new { codigo = "CONVERSA_TEXTO_COM_ANEXO_LONGO" });

            var tamanhoImagem = dimensoes is { } medida ? $", {medida.Largura} × {medida.Altura} px" : "";
            dados = new EnviarMensagemConversaRequest
            {
                OperacaoId = dados.OperacaoId,
                SomenteSimulacao = true,
                ModoGeracao = dados.ModoGeracao,
                AnexoSimulacao = anexo,
                MimeAnexo = formato switch
                {
                    "PNG" => "image/png", "JPEG" => "image/jpeg", _ => "application/pdf"
                },
                Mensagem = $"{texto}\n\n[Anexo recebido na simulação: {formato}, {anexo.Length} bytes{tamanhoImagem}.]"
            };
        }
        return ResultadoGeracao(await geracao.EnviarAsync(usuario, vidaId, conversaId, dados, ct));
    }

    [HttpPost("conversas/{conversaId:guid}/mensagens/{mensagemId:guid}/regenerar")]
    [EnableRateLimiting("GeracaoConversa")]
    public async Task<IActionResult> Regenerar(Guid vidaId, Guid conversaId, Guid mensagemId,
        RegenerarRespostaConversaRequest dados, [FromServices] IGeracaoConversas geracao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.OperacaoId == Guid.Empty)
            return BadRequest(new { codigo = "CONVERSA_OPERACAO_OBRIGATORIA" });
        if (ValidarModoGeracao(dados.SomenteSimulacao, dados.ModoGeracao) is { } rejeicao)
            return rejeicao;

        return ResultadoGeracao(await geracao.RegenerarAsync(usuario, vidaId, conversaId, mensagemId, dados.OperacaoId, ct));
    }

    private static string? FormatoAnexo(ReadOnlySpan<byte> arquivo)
    {
        if (arquivo.Length is < 8 or > 1_048_576) return null;
        if (arquivo.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "PNG";
        if (arquivo.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF })) return "JPEG";
        return arquivo.StartsWith("%PDF-"u8) ? "PDF" : null;
    }

    private static (int Largura, int Altura)? DimensoesImagem(ReadOnlySpan<byte> arquivo, string? formato)
    {
        if (formato == "PNG" && arquivo.Length >= 33 &&
            BinaryPrimitives.ReadUInt32BigEndian(arquivo[8..]) == 13 &&
            arquivo.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            var largura = BinaryPrimitives.ReadInt32BigEndian(arquivo[16..]);
            var altura = BinaryPrimitives.ReadInt32BigEndian(arquivo[20..]);
            return largura > 0 && altura > 0 ? (largura, altura) : null;
        }

        if (formato != "JPEG") return null;
        var posicao = 2;
        while (posicao < arquivo.Length && arquivo[posicao++] == 0xFF)
        {
            while (posicao < arquivo.Length && arquivo[posicao] == 0xFF) posicao++;
            if (posicao >= arquivo.Length) return null;
            var marcador = arquivo[posicao++];
            if (marcador is 0xDA or 0xD9 or 0 || posicao + 2 > arquivo.Length) return null;
            var comprimento = BinaryPrimitives.ReadUInt16BigEndian(arquivo[posicao..]);
            if (comprimento < 2 || comprimento > arquivo.Length - posicao) return null;
            if (marcador is 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC5 or 0xC6 or 0xC7
                or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF)
            {
                if (comprimento < 8) return null;
                var altura = BinaryPrimitives.ReadUInt16BigEndian(arquivo[(posicao + 3)..]);
                var largura = BinaryPrimitives.ReadUInt16BigEndian(arquivo[(posicao + 5)..]);
                return largura > 0 && altura > 0 ? (largura, altura) : null;
            }
            posicao += comprimento;
        }
        return null;
    }

    private ConfiguracaoSimulacaoIa Simulacao =>
        HttpContext.RequestServices.GetRequiredService<ConfiguracaoSimulacaoIa>();

    private bool SimulacaoHabilitada() => Simulacao.Habilitada;

    private string ObterModoGeracao(ConfiguracaoSimulacaoIa simulacao) =>
        ModoConversa.Obter(simulacao, HttpContext.RequestServices.GetRequiredService<IConfiguration>());

    private IActionResult? ValidarModoGeracao(bool somenteSimulacao, string? solicitado)
    {
        var simulacao = Simulacao;
        var atual = ObterModoGeracao(simulacao);
        if (solicitado is not null && solicitado != atual)
            return Conflict(new { codigo = "CONVERSA_MODO_ALTERADO" });
        if (somenteSimulacao && !simulacao.Habilitada)
            return StatusCode(503, new { codigo = "IA_SIMULACAO_LOCAL_DESATIVADA" });
        if (atual == ModoConversa.Indisponivel)
            return StatusCode(503, new { codigo = "IA_INDISPONIVEL" });
        return null;
    }

    private IActionResult ResultadoGeracao((ResultadoGeracaoConversa Estado, RespostaGeradaConversa? Resposta) geracao)
    {
        var (resultado, resposta) = geracao;
        return resultado switch
        {
            ResultadoGeracaoConversa.Sucesso => Ok(resposta),
            ResultadoGeracaoConversa.Processando => Accepted(resposta),
            ResultadoGeracaoConversa.NaoEncontrada => NotFound(),
            ResultadoGeracaoConversa.Proibida => Forbid(),
            ResultadoGeracaoConversa.Conflito => Conflict(new { codigo = "CONVERSA_OPERACAO_EM_CONFLITO" }),
            ResultadoGeracaoConversa.CotaAnexoInsuficiente => Conflict(new { codigo = "CONVERSA_COTA_ANEXO_INSUFICIENTE" }),
            ResultadoGeracaoConversa.SaldoInsuficiente => StatusCode(402, new { codigo = "CREDITOS_IA_INSUFICIENTES" }),
            ResultadoGeracaoConversa.Indisponivel => StatusCode(503, new { codigo = "IA_INDISPONIVEL" }),
            ResultadoGeracaoConversa.Interrompida => Conflict(new { codigo = "GERACAO_IA_INTERROMPIDA", resposta }),
            ResultadoGeracaoConversa.Falhou => StatusCode(502, new { codigo = "GERACAO_IA_FALHOU", resposta }),
            _ => throw new InvalidOperationException("Resultado de geração desconhecido.")
        };
    }

    [HttpPost("conversas/{conversaId:guid}/geracoes/{operacaoId:guid}/interromper")]
    public async Task<IActionResult> Interromper(Guid vidaId, Guid conversaId, Guid operacaoId,
        [FromServices] IGeracaoConversas geracao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var resultado = await geracao.InterromperAsync(usuario, vidaId, conversaId, operacaoId, ct);
        return resultado switch
        {
            ResultadoGeracaoConversa.Interrompida => NoContent(),
            ResultadoGeracaoConversa.NaoEncontrada => NotFound(),
            ResultadoGeracaoConversa.Conflito => Conflict(new { codigo = "GERACAO_IA_JA_FINALIZADA" }),
            _ => throw new InvalidOperationException("Resultado de interrupção desconhecido.")
        };
    }

    [HttpPut("conversas/{conversaId:guid}/categoria")]
    public Task<IActionResult> DefinirCategoria(Guid vidaId, Guid conversaId, CategoriaConversaRequest dados, CancellationToken ct)
        => Classificar(vidaId, conversaId, dados.CategoriaId, ct);

    [HttpDelete("conversas/{conversaId:guid}/categoria")]
    public Task<IActionResult> RemoverCategoria(Guid vidaId, Guid conversaId, CancellationToken ct)
        => Classificar(vidaId, conversaId, null, ct);

    private async Task<IActionResult> Classificar(Guid vida, Guid conversa, Guid? categoria, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await conversas.ClassificarAsync(usuario, vida, conversa, categoria, ct))
            : Unauthorized();

    [HttpPut("conversas/{conversaId:guid}/titulo")]
    public async Task<IActionResult> Renomear(Guid vidaId, Guid conversaId, TituloConversaRequest dados, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await conversas.EditarAsync(usuario, vidaId, conversaId, dados.Titulo, null, ct))
            : Unauthorized();

    [HttpPut("conversas/{conversaId:guid}/arquivo")]
    public Task<IActionResult> Arquivar(Guid vidaId, Guid conversaId, CancellationToken ct)
        => Arquivo(vidaId, conversaId, true, ct);

    [HttpDelete("conversas/{conversaId:guid}/arquivo")]
    public Task<IActionResult> Desarquivar(Guid vidaId, Guid conversaId, CancellationToken ct)
        => Arquivo(vidaId, conversaId, false, ct);

    [HttpPut("conversas/{conversaId:guid}/favorito")]
    public Task<IActionResult> Favoritar(Guid vidaId, Guid conversaId, Guid? compartilhamentoId, CancellationToken ct)
        => Favorito(vidaId, conversaId, compartilhamentoId, true, ct);

    [HttpDelete("conversas/{conversaId:guid}/favorito")]
    public Task<IActionResult> Desfavoritar(Guid vidaId, Guid conversaId, Guid? compartilhamentoId, CancellationToken ct)
        => Favorito(vidaId, conversaId, compartilhamentoId, false, ct);

    [HttpPost("conversas/{conversaId:guid}/compartilhamentos")]
    public async Task<IActionResult> Compartilhar(Guid vidaId, Guid conversaId, CompartilharConversaRequest dados,
        CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var (resultado, id) = await conversas.CompartilharAsync(usuario, vidaId, conversaId, dados, ct);
        return resultado == OperacaoConversa.Sucesso
            ? CreatedAtAction(nameof(Mensagens), new { vidaId, conversaId, compartilhamentoId = id },
                new { compartilhamentoId = id })
            : Responder(resultado);
    }

    [HttpDelete("conversas/{conversaId:guid}/compartilhamentos/{compartilhamentoId:guid}")]
    public async Task<IActionResult> Revogar(Guid vidaId, Guid conversaId, Guid compartilhamentoId, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await conversas.RevogarAsync(usuario, vidaId, conversaId, compartilhamentoId, ct))
            : Unauthorized();

    [HttpGet("conversas/{conversaId:guid}/mensagens/{mensagemId:guid}/memorias")]
    public async Task<IActionResult> MemoriasUtilizadas(Guid vidaId, Guid conversaId, Guid mensagemId,
        Guid? compartilhamentoId, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var itens = await conversas.MemoriasUtilizadasAsync(usuario, vidaId, conversaId, mensagemId,
            compartilhamentoId, pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpGet("conversas/{conversaId:guid}/memorias/disponiveis")]
    public async Task<IActionResult> MemoriasDisponiveis(Guid vidaId, Guid conversaId,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var itens = await conversas.MemoriasDisponiveisAsync(usuario, vidaId, conversaId, pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpGet("conversas/{conversaId:guid}/memorias/bloqueadas")]
    public async Task<IActionResult> MemoriasBloqueadas(Guid vidaId, Guid conversaId,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var itens = await conversas.MemoriasBloqueadasAsync(usuario, vidaId, conversaId, pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpPut("conversas/{conversaId:guid}/memorias/bloqueadas/{memoriaId:guid}")]
    public Task<IActionResult> BloquearMemoria(Guid vidaId, Guid conversaId, Guid memoriaId, CancellationToken ct)
        => AlterarBloqueio(vidaId, conversaId, memoriaId, true, ct);

    [HttpDelete("conversas/{conversaId:guid}/memorias/bloqueadas/{memoriaId:guid}")]
    public Task<IActionResult> DesbloquearMemoria(Guid vidaId, Guid conversaId, Guid memoriaId, CancellationToken ct)
        => AlterarBloqueio(vidaId, conversaId, memoriaId, false, ct);

    private async Task<IActionResult> AlterarBloqueio(Guid vidaId, Guid conversaId, Guid memoriaId,
        bool bloquear, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await conversas.AlterarBloqueioMemoriaAsync(usuario, vidaId, conversaId, memoriaId, bloquear, ct))
            : Unauthorized();

    [HttpGet("pesquisa")]
    public async Task<IActionResult> Pesquisar(Guid vidaId, [Required, StringLength(120)] string termo,
        Guid? categoria, DateOnly? de, DateOnly? ate, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (string.IsNullOrWhiteSpace(termo) || de > ate)
            return BadRequest(new { codigo = "PESQUISA_FILTRO_INVALIDO" });

        var itens = await conversas.PesquisarAsync(usuario, vidaId, termo.Trim(), categoria, de, ate, pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    private async Task<IActionResult> Arquivo(Guid vidaId, Guid conversaId, bool arquivar, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await conversas.EditarAsync(usuario, vidaId, conversaId, null, arquivar, ct))
            : Unauthorized();

    private async Task<IActionResult> Favorito(Guid vidaId, Guid conversaId, Guid? compartilhamentoId,
        bool favoritar, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await conversas.AlterarFavoritoAsync(usuario, vidaId, conversaId, compartilhamentoId, favoritar, ct))
            : Unauthorized();

    private IActionResult Responder(OperacaoConversa resultado) => resultado switch
    {
        OperacaoConversa.Sucesso => NoContent(),
        OperacaoConversa.NaoEncontrada => NotFound(),
        OperacaoConversa.Proibida => Forbid(),
        OperacaoConversa.CategoriaInvalida => BadRequest(new { codigo = "CONVERSA_CATEGORIA_INVALIDA" }),
        OperacaoConversa.NomePastaEmUso => Conflict(new { codigo = "CONVERSA_NOME_PASTA_EM_USO" }),
        OperacaoConversa.DestinatariosInvalidos => BadRequest(new { codigo = "CONVERSA_DESTINATARIOS_INVALIDOS" }),
        _ => throw new InvalidOperationException("Resultado de conversa desconhecido.")
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
