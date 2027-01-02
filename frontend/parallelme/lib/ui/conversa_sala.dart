import 'dart:convert';

import 'package:file_selector/file_selector.dart';
import 'package:file_saver/file_saver.dart';
import 'package:flutter/foundation.dart' show Uint8List, kIsWeb;
import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import '../api/uuid.dart';
import 'ajuda.dart' show abrirRelatoRespostaIa;
import 'conversa_memorias.dart';
import 'conversa_voz.dart';
import 'conversa_preferencias.dart';
import 'exportar_conversa.dart';
import 'leitor_nativo.dart';
import 'registros_vida.dart' show SugestoesMemoriaTela;
import 'cosmos.dart';
import 'decisoes_ui.dart';

part 'leitura_conversas.dart';
part 'organizar_conversa.dart';
part 'enviar_conversa.dart';
part 'previa_anexo_conversa.dart';
part 'biblioteca_anexos_conversa.dart';

String tituloConversa(Dados dados) {
  for (final campo in ['titulo', 'tituloSugerido']) {
    final titulo = dados[campo] as String?;
    if (titulo != null && titulo.trim().isNotEmpty) return titulo;
  }
  return 'Conversa sem título';
}

String rotuloAcessoConversa(Dados dados) {
  if (dados['modo'] == 2) return 'Cópia compartilhada';
  if (dados['compartilhamentoId'] != null) return 'Conversa compartilhada';
  return dados['statusConversa'] == 2 ? 'Arquivada' : 'Privada';
}

String rotaComCompartilhamento(
  String rota,
  String? compartilhamento, [
  Map<String, String> consulta = const {},
]) => consulta.isEmpty && compartilhamento == null
    ? rota
    : Uri.parse(rota)
          .replace(
            queryParameters: {
              ...consulta,
              if (compartilhamento != null)
                'compartilhamentoId': compartilhamento,
            },
          )
          .toString();

class ConversaSala extends StatefulWidget {
  const ConversaSala({
    super.key,
    required this.api,
    required this.rota,
    required this.item,
    required this.proprietaria,
    required this.edita,
    required this.vidaNome,
    this.pontoPesquisa,
    this.rascunhoInicial = '',
  });

  final ParallelMeApi api;
  final String rota;
  final Dados item;
  final bool proprietaria;
  final bool edita;
  final String vidaNome;
  final String rascunhoInicial;
  final ({String mensagemId, int numeroSequencial})? pontoPesquisa;

  @override
  State<ConversaSala> createState() => _ConversaSalaState();
}

enum _ModoGeracao {
  indisponivel('INDISPONIVEL'),
  local('SIMULACAO_LOCAL'),
  demonstracao('DEMONSTRACAO'),
  real('REAL');

  const _ModoGeracao(this.codigo);
  final String codigo;

  bool get simulacao => this == local || this == demonstracao;
  bool get ativo => this != indisponivel;

  String get rotulo => switch (this) {
    indisponivel => 'Consultar disponibilidade',
    local => 'Simulação local',
    demonstracao => 'Modo demonstrativo',
    real => 'IA real · OpenAI',
  };

  String get descricao => switch (this) {
    indisponivel => 'O envio será liberado quando houver um modo disponível.',
    local => 'O servidor gera respostas de teste para esta conversa.',
    demonstracao =>
      'Você recebe respostas de exemplo do ParallelMe. O uso segue os créditos do seu plano.',
    real =>
      'A OpenAI recebe o texto e o contexto autorizado da conversa. O uso segue os créditos do seu plano.',
  };

  static _ModoGeracao ler(Dados dados) {
    final codigo = dados['modoGeracao'];
    if (codigo != null) {
      return values.firstWhere(
        (modo) => modo.codigo == codigo,
        orElse: () => indisponivel,
      );
    }

    if (dados['simulacaoHabilitada'] != true) return indisponivel;
    return dados['demonstracaoPublica'] == true ? demonstracao : local;
  }
}

class _Pedido {
  _Pedido({
    required this.modo,
    this.texto,
    this.origem,
    this.anexo,
    this.voz = false,
  });

  String? resposta;

  final String id = novoUuid();
  final _ModoGeracao modo;
  final bool voz;
  final String? texto;
  final String? origem;
  final ({String nome, String base64})? anexo;
}

class _ConversaSalaState extends State<ConversaSala> {
  late final _texto = TextEditingController(text: widget.rascunhoInicial);
  final _rolagem = ScrollController();
  late Dados _item = {...widget.item};
  final _mensagens = <Dados>[];
  late final _compartilhamento = widget.item['compartilhamentoId'] as String?;
  late _PontoMensagem? _pontoPesquisa = widget.pontoPesquisa;
  bool get _noResultado => _pontoPesquisa != null;
  bool _buscando = false;
  bool _abriu = false;
  _ModoGeracao _modoGeracao = _ModoGeracao.indisponivel;
  bool _maisAntigas = false;
  int _leitura = 0;
  String? _erroHistorico;
  String? _erro;
  String? _aviso;
  _Pedido? _pedido;
  ({String nome, String base64})? _anexo;
  bool _selecionandoAnexo = false;
  bool _enviando = false;
  bool _interrompendo = false;
  bool _alterando = false;

  bool get _arquivada => _item['statusConversa'] == 2;
  bool get _podeEditar =>
      widget.proprietaria &&
      widget.edita &&
      !_arquivada &&
      _abriu &&
      !_noResultado;
  bool get _podeEnviar => _podeEditar && _modoGeracao.ativo;
  bool get _podeAnexar => _podeEnviar && _modoGeracao.simulacao;
  bool get _livre =>
      _pedido == null && !_enviando && !_alterando && !_interrompendo;

  @override
  void initState() {
    super.initState();
    _historico();
  }

  @override
  void dispose() {
    _texto.dispose();
    _rolagem.dispose();
    super.dispose();
  }

  Future<void> _historico({bool antigas = false}) async {
    if (antigas && (_buscando || _mensagens.isEmpty)) return;
    final leitura = ++_leitura;
    setState(() {
      _buscando = true;
      _erroHistorico = null;
    });
    try {
      final ponto = _pontoPesquisa;
      final resposta = await widget.api.consultar(
        rotaComCompartilhamento('${widget.rota}/mensagens', _compartilhamento, {
          'maisRecentes': 'true',
          'informarSimulacao': 'true',
          if (antigas) 'antesDe': '${_mensagens.last['numeroSequencial']}',
          if (!antigas && ponto != null)
            'antesDe': '${ponto.numeroSequencial + 1}',
        }),
      );
      if (!mounted || leitura != _leitura) return;
      if (resposta is List) {
        throw const ApiFalha(
          'Atualize o backend para a versão com histórico e simulação do chat Flutter.',
        );
      }
      final dados = objeto(resposta);
      final itens = lista(dados['mensagens']);
      setState(() {
        if (!antigas) _mensagens.clear();
        _mensagens.addAll(itens);
        _maisAntigas = itens.length == 30;
        _modoGeracao = _ModoGeracao.ler(dados);
        _abriu = true;
        if (!antigas &&
            ponto != null &&
            !itens.any((m) => m['mensagemId'] == ponto.mensagemId)) {
          _erroHistorico = 'A mensagem encontrada está indisponível.';
        }
      });
      if (!antigas && _rolagem.hasClients) _rolagem.jumpTo(0);
    } catch (erro) {
      if (!mounted || leitura != _leitura) return;
      setState(() {
        _modoGeracao = _ModoGeracao.indisponivel;
        if (erro is ApiFalha && (erro.status == 403 || erro.status == 404)) {
          _abriu = false;
          _mensagens.clear();
          _maisAntigas = false;
        }
        _erroHistorico = erroVisivel(erro);
      });
    } finally {
      if (mounted && leitura == _leitura) setState(() => _buscando = false);
    }
  }

  Future<void> _verModoGeracao() async {
    if (!_podeEditar || !_livre || _buscando) return;
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _ModoGeracaoTela(
          api: widget.api,
          rota: widget.rota,
          modo: _modoGeracao,
        ),
      ),
    );
    if (mounted) await _historico();
  }

  Future<void> _buscarNaConversa() async {
    if (!_abriu || !_livre || _buscando) return;
    final caminho = Uri.parse(widget.rota).pathSegments;
    final rotaPesquisa = Uri(
      pathSegments: [...caminho.take(3), 'pesquisa', 'conversas', caminho.last],
    ).toString();
    final ponto = await Navigator.of(context).push<_PontoMensagem>(
      MaterialPageRoute(
        builder: (_) => _BuscarMensagemTela(
          api: widget.api,
          rota: rotaPesquisa,
          compartilhamento: _compartilhamento,
        ),
      ),
    );
    if (!mounted || ponto == null) return;
    setState(() => _pontoPesquisa = ponto);
    await _historico();
  }

  Future<void> _selecionarAnexo() async {
    if (!_livre || !_podeAnexar || _selecionandoAnexo) return;
    setState(() => _selecionandoAnexo = true);
    try {
      final arquivo = await openFile();
      if (!mounted || arquivo == null || !_podeAnexar || !_livre) return;
      final nome = arquivo.name;
      final extensao = nome.split('.').last.toLowerCase();
      final tamanho = await arquivo.length();
      if (!mounted) return;
      if (!const {'png', 'jpg', 'jpeg', 'pdf'}.contains(extensao) ||
          tamanho < 8 || tamanho > 1048576) {
        setState(() => _erro = 'Escolha um PNG, JPEG ou PDF de até 1 MiB.');
        return;
      }
      final bytes = await arquivo.readAsBytes();
      if (!mounted || !_podeAnexar || !_livre) return;
      if (bytes.length != tamanho) {
        setState(() => _erro = 'O arquivo mudou. Selecione-o novamente.');
        return;
      }
      setState(() {
        _erro = null;
        _anexo = (nome: nome, base64: base64Encode(bytes));
      });
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _selecionandoAnexo = false);
    }
  }

  Future<void> _enviar() async {
    final mensagem = _texto.text.trim();
    final anexo = _anexo;
    final limite = anexo == null ? 4000 : 3900;
    final modo = _modoGeracao;
    if (!_podeEnviar || !_livre || _selecionandoAnexo ||
        (anexo != null && !_podeAnexar) ||
        mensagem.isEmpty || mensagem.length > limite) return;
    if (anexo != null) {
      setState(() => _selecionandoAnexo = true);
      try {
        final confirmou = await Navigator.of(context).push<bool>(
          MaterialPageRoute(
            builder: (_) => _RevisarAnexoConversa(
              nome: anexo.nome,
              mensagem: mensagem,
            ),
          ),
        );
        if (confirmou != true || !mounted || !_podeAnexar || !_livre ||
            modo != _modoGeracao) return;
      } finally {
        if (mounted) setState(() => _selecionandoAnexo = false);
      }
    }
    _texto.clear();
    setState(() => _anexo = null);
    _executar(_Pedido(modo: modo, texto: mensagem, anexo: anexo));
  }

  Future<void> _abrirVoz() async {
    if (!vozConversaDisponivel || !_podeEnviar || !_livre || _selecionandoAnexo) {
      return;
    }
    final modoDaSessao = _modoGeracao;
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => VozConversaTela(
          modo: modoDaSessao.rotulo,
          responder: (texto) => _responderVoz(texto, modoDaSessao),
        ),
      ),
    );
  }

  Future<String> _responderVoz(String texto, _ModoGeracao modoDaSessao) async {
    if (!mounted || !_podeEnviar || !_livre) {
      throw const ApiFalha('Volte ao chat para conferir o modo e o envio pendente.');
    }
    if (_modoGeracao != modoDaSessao) {
      throw const ApiFalha(
        'O modo da conversa mudou. Volte ao chat e abra a conversa por voz novamente.',
      );
    }
    final pedido = _Pedido(modo: modoDaSessao, texto: texto, voz: true);
    await _executar(pedido);
    final resposta = pedido.resposta;
    if (resposta != null && resposta.trim().isNotEmpty) return resposta;
    throw ApiFalha(
      _erro ?? _aviso ?? 'A resposta ainda está no chat. Confira o envio antes de continuar.',
    );
  }

  void _regenerar(String mensagemId) {
    if (!_podeEnviar || !_livre) return;
    _executar(_Pedido(modo: _modoGeracao, origem: mensagemId));
  }

  Future<void> _executar(_Pedido pedido) async {
    if (_enviando || _interrompendo || !_podeEnviar ||
        pedido.modo != _modoGeracao) return;
    setState(() {
      _pedido = pedido;
      _enviando = true;
      _erro = null;
      _aviso = null;
    });
    try {
      final origem = pedido.origem;
      final rota = origem == null
          ? '${widget.rota}/mensagens'
          : '${widget.rota}/mensagens/$origem/regenerar';
      for (var tentativa = 0; tentativa < 3; tentativa++) {
        final resposta = objeto(
          await widget.api.gravar('POST', rota, {
            'operacaoId': pedido.id,
            'somenteSimulacao': pedido.modo.simulacao,
            'modoGeracao': pedido.modo.codigo,
            if (origem == null) 'mensagem': pedido.texto,
            if (pedido.anexo case final anexo?) 'anexoSimulacao': anexo.base64,
          }, limite: Duration(seconds: pedido.modo.simulacao ? 45 : 65)),
        );
        if (!mounted || !identical(_pedido, pedido)) return;
        if (resposta['conteudo'] case final String conteudo) {
          pedido.resposta = conteudo;
          setState(() => _pedido = null);
          await _historico();
          return;
        }
        if (tentativa < 2) {
          await Future<void>.delayed(Duration(seconds: tentativa == 0 ? 4 : 8));
          if (!mounted ||
              !identical(_pedido, pedido) ||
              _interrompendo ||
              !_podeEnviar ||
              pedido.modo != _modoGeracao)
            return;
        }
      }
      setState(() => _aviso = 'A resposta ainda está em processamento.');
      await _historico();
    } catch (erro) {
      if (!mounted || !identical(_pedido, pedido)) return;
      final status = erro is ApiFalha ? erro.status : null;
      final codigo = erro is ApiFalha ? erro.codigo : null;
      final incerto =
          status == null ||
          status == 429 ||
          (status >= 500 &&
              codigo != 'GERACAO_IA_FALHOU' &&
              codigo != 'IA_SIMULACAO_LOCAL_DESATIVADA' &&
              codigo != 'IA_INDISPONIVEL');
      setState(() {
        _erro = erroVisivel(erro);
        if (!incerto) {
          _pedido = null;
          _restaurarRascunho(pedido);
        }
      });
      await _historico();
    } finally {
      if (mounted) setState(() => _enviando = false);
    }
  }

  void _restaurarRascunho(_Pedido pedido) {
    if (pedido.voz) return;
    if (pedido.texto case final String texto) {
      _texto.text = texto;
      _anexo = pedido.anexo;
    }
  }

  Future<void> _interromper() async {
    final pendente = _pedido;
    if (pendente == null || _interrompendo) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar interrupção da resposta',
      item: 'Resposta em andamento',
      efeito:
          'A API tentará encerrar a geração se ela ainda estiver em andamento.',
      confirmar: 'Interromper geração',
      icone: Icons.stop_circle_outlined,
    );
    if (!confirmou ||
        !mounted ||
        _interrompendo ||
        !identical(_pedido, pendente))
      return;
    setState(() => _interrompendo = true);
    try {
      await widget.api.gravar(
        'POST',
        '${widget.rota}/geracoes/${pendente.id}/interromper',
        {},
      );
      if (!mounted || !identical(_pedido, pendente)) return;
      setState(() {
        _pedido = null;
        _erro = null;
        _aviso = 'Geração interrompida.';
        _restaurarRascunho(pendente);
      });
      await _historico();
    } catch (erro) {
      if (!mounted || !identical(_pedido, pendente)) return;
      if (erro is ApiFalha && erro.codigo == 'GERACAO_IA_JA_FINALIZADA') {
        setState(() {
          _aviso = 'A geração já foi finalizada.';
          _pedido = null;
        });
        await _historico();
      } else {
        setState(() => _erro = erroVisivel(erro));
      }
    } finally {
      if (mounted) setState(() => _interrompendo = false);
    }
  }

  Future<void> _alterar(String acao) async {
    if (_alterando || !_livre) return;
    setState(() {
      _alterando = true;
      _erro = null;
    });
    try {
      switch (acao) {
        case 'favorito':
          final favorito = _item['favorita'] != true;
          final rota = rotaComCompartilhamento(
            '${widget.rota}/favorito',
            _compartilhamento,
          );
          if (favorito) {
            await widget.api.gravar('PUT', rota, {});
          } else {
            await widget.api.excluir(rota);
          }
          if (mounted) setState(() => _item['favorita'] = favorito);
          break;
        case 'arquivo':
          if (_arquivada) {
            await widget.api.excluir('${widget.rota}/arquivo');
          } else {
            await widget.api.gravar('PUT', '${widget.rota}/arquivo', {});
          }
          if (mounted)
            setState(() => _item['statusConversa'] = _arquivada ? 1 : 2);
          break;
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _alterando = false);
    }
  }

  Future<void> _renomear() async {
    if (!widget.proprietaria || !_abriu || !_livre) return;
    final novo = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => _EditarTituloConversaTela(
          api: widget.api,
          rota: widget.rota,
          titulo: _item['titulo'] as String?,
          sugerido: _item['tituloSugerido'] as String?,
        ),
      ),
    );
    if (novo == null || !mounted) return;
    setState(() {
      _item['titulo'] = novo.isEmpty ? null : novo;
      _item['tituloSugerido'] = null;
    });
  }

  Future<void> _revisarArquivo() async {
    if (!widget.proprietaria || !_abriu || !_livre) return;
    final arquivada = _arquivada;
    final acao = arquivada ? 'Desarquivar conversa' : 'Arquivar conversa';
    final confirmou = await revisarAcao(
      context,
      titulo: acao,
      item: tituloConversa(_item),
      efeito: arquivada
          ? 'A conversa voltará à lista principal.'
          : 'A conversa ficará na lista de arquivadas e poderá ser aberta para leitura.',
      confirmar: acao,
      icone: arquivada ? Icons.unarchive_outlined : Icons.archive_outlined,
      dados: [
        ('Realidade', widget.vidaNome),
        ('Situação atual', arquivada ? 'Arquivada' : 'Ativa'),
      ],
    );
    if (confirmou && mounted && _arquivada == arquivada) {
      await _alterar('arquivo');
    }
  }

  Future<void> _classificar() async {
    if (!_podeEditar || !_livre) return;
    final caminho = Uri.parse(widget.rota).pathSegments;
    final categoria = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => _CategoriaConversaTela(
          api: widget.api,
          rota: widget.rota,
          rotaCategorias: Uri(
            pathSegments: [...caminho.take(3), 'historias', 'categorias'],
          ).toString(),
          atual: _item['categoriaId'] as String?,
        ),
      ),
    );
    if (categoria == null || !mounted) return;
    setState(() => _item['categoriaId'] = categoria.isEmpty ? null : categoria);
  }

  Future<void> _compartilhar() async {
    if (!_podeEditar || !_livre || _compartilhamento != null) return;
    final caminho = Uri.parse(widget.rota).pathSegments;
    final enviou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _PrepararCompartilhamentoTela(
          api: widget.api,
          rota: '${widget.rota}/compartilhamentos',
          rotaParticipantes: Uri(
            pathSegments: [...caminho.take(3), 'participantes'],
          ).toString(),
          titulo: tituloConversa(_item),
        ),
      ),
    );
    if (enviou == true && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Conversa compartilhada.')),
      );
    }
  }

  void _abrir(Widget tela) =>
      Navigator.of(context).push<void>(MaterialPageRoute(builder: (_) => tela));

  @override
  Widget build(BuildContext context) {
    final originais = _mensagens
        .takeWhile((m) => m['papel'] != 2)
        .where((m) => m['papel'] == 3 && m['respostaOriginalId'] == null);
    final ultimaOriginal = originais.isEmpty ? null : originais.first;
    return Scaffold(
      appBar: AppBar(
        title: Text(
          tituloConversa(_item),
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
        ),
        actions: [
          IconButton(
            tooltip: 'Exportar conversa',
            icon: const Icon(Icons.download_outlined),
            onPressed: _abriu && _livre
                ? () => _abrir(
                    ExportarConversaTela(
                      tituloConversa: tituloConversa(_item),
                      api: widget.api,
                      rota: widget.rota,
                      compartilhamento: _compartilhamento,
                    ),
                  )
                : null,
          ),
          IconButton(
            tooltip: _item['favorita'] == true
                ? 'Remover dos favoritos'
                : 'Favoritar conversa',
            onPressed: _abriu && _livre ? () => _alterar('favorito') : null,
            icon: Icon(
              _item['favorita'] == true
                  ? Icons.star_rounded
                  : Icons.star_outline_rounded,
            ),
          ),
          PopupMenuButton<String>(
            tooltip: 'Opções da conversa',
            enabled: _abriu && _livre,
            onSelected: (opcao) {
              switch (opcao) {
                case 'titulo':
                  _renomear();
                  break;
                case 'arquivo':
                  _revisarArquivo();
                  break;
                case 'compartilhar':
                  _compartilhar();
                  break;
                case 'categoria':
                  _classificar();
                  break;
                case 'buscar':
                  _buscarNaConversa();
                  break;
                case 'resumo':
                  _abrir(
                    ResumoConversaTela(
                      api: widget.api,
                      rota: rotaComCompartilhamento(
                        '${widget.rota}/resumo',
                        _compartilhamento,
                      ),
                    ),
                  );
                  break;
                case 'sugestoes':
                  final segmentos = Uri.parse(widget.rota).pathSegments;
                  _abrir(SugestoesMemoriaTela(
                    api: widget.api,
                    rotaMemorias: Uri(pathSegments: [...segmentos.take(3), 'memorias']).toString(),
                  ));
                  break;
                case 'memorias':
                  _abrir(
                    MemoriasConversaTela(
                      api: widget.api,
                      rota: widget.rota,
                      edita: _podeEditar,
                      bloqueadas: _arquivada,
                    ),
                  );
                  break;
                case 'anexos':
                  _abrir(_BibliotecaAnexosConversa(
                    api: widget.api,
                    rota: widget.rota,
                    titulo: tituloConversa(_item),
                    abrirMensagem: (anexo) => _abrir(
                      ConversaSala(
                        api: widget.api,
                        rota: widget.rota,
                        item: _item,
                        proprietaria: widget.proprietaria,
                        edita: widget.edita,
                        vidaNome: widget.vidaNome,
                        pontoPesquisa: (
                          mensagemId: anexo['mensagemId'] as String,
                          numeroSequencial: anexo['numeroSequencial'] as int,
                        ),
                      ),
                    ),
                  ));
                  break;
                case 'personalidade':
                  _abrir(
                    PersonalidadeIaTela.conversa(
                      api: widget.api,
                      rota: '${widget.rota}/personalidade',
                    ),
                  );
              }
            },
            itemBuilder: (_) => [
              const PopupMenuItem(
                value: 'buscar',
                child: Text('Buscar nesta conversa'),
              ),
              const PopupMenuItem(
                value: 'resumo',
                child: Text('Resumo da conversa'),
              ),
              if (widget.proprietaria && _compartilhamento == null)
                const PopupMenuItem(value: 'anexos', child: Text('Anexos da conversa')),
              if (widget.proprietaria) ...[
                const PopupMenuItem(value: 'titulo', child: Text('Renomear')),
                PopupMenuItem(
                  value: 'arquivo',
                  child: Text(_arquivada ? 'Desarquivar' : 'Arquivar'),
                ),
                const PopupMenuItem(
                  value: 'memorias',
                  child: Text('Memórias e bloqueios'),
                ),
                if (widget.edita)
                  const PopupMenuItem(
                    value: 'sugestoes',
                    child: Text('Sugestões de memória'),
                  ),
                if (_podeEditar)
                  const PopupMenuItem(
                    value: 'compartilhar',
                    child: Text('Compartilhar conversa'),
                  ),
                if (_podeEditar)
                  const PopupMenuItem(
                    value: 'categoria',
                    child: Text('Categoria da conversa'),
                  ),
                if (_podeEditar)
                  const PopupMenuItem(
                    value: 'personalidade',
                    child: Text('Personalidade da IA'),
                  ),
              ],
            ],
          ),
        ],
      ),
      body: SafeArea(
        top: false,
        child: Center(
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 960),
            child: Column(
              children: [
                Padding(
                  padding: const EdgeInsets.fromLTRB(16, 4, 12, 6),
                  child: Row(
                    children: [
                      const Icon(Icons.auto_awesome_outlined, color: ciano),
                      const SizedBox(width: 8),
                      Expanded(
                        child: Text(
                          '${widget.vidaNome} · ${rotuloAcessoConversa(_item)}',
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(
                            color: Theme.of(
                              context,
                            ).colorScheme.onSurfaceVariant,
                          ),
                        ),
                      ),
                      IconButton(
                        tooltip: 'Atualizar conversa',
                        onPressed: _buscando ? null : () => _historico(),
                        icon: const Icon(Icons.refresh_rounded),
                      ),
                    ],
                  ),
                ),
                const Divider(height: 1, color: borda),
                if (_noResultado)
                  Padding(
                    padding: const EdgeInsets.symmetric(horizontal: 12),
                    child: Align(
                      alignment: Alignment.centerRight,
                      child: TextButton.icon(
                        onPressed: _buscando
                            ? null
                            : () {
                                setState(() => _pontoPesquisa = null);
                                _historico();
                              },
                        icon: const Icon(Icons.arrow_downward_rounded),
                        label: const Text('Ir para mensagens recentes'),
                      ),
                    ),
                  ),
                if (_erroHistorico != null)
                  Padding(
                    padding: const EdgeInsets.all(12),
                    child: Aviso(_erroHistorico!, erro: true),
                  ),
                Expanded(
                  child: _mensagens.isEmpty
                      ? Center(
                          child: _buscando
                              ? const CircularProgressIndicator()
                              : _erroHistorico != null
                              ? OutlinedButton(
                                  onPressed: () => _historico(),
                                  child: const Text('Recarregar histórico'),
                                )
                              : const Padding(
                                  padding: EdgeInsets.all(24),
                                  child: Text(
                                    'O começo de um diálogo com seu eu paralelo.',
                                    textAlign: TextAlign.center,
                                  ),
                                ),
                        )
                      : ListView.builder(
                          controller: _rolagem,
                          reverse: true,
                          padding: const EdgeInsets.all(14),
                          itemCount: _mensagens.length + (_maisAntigas ? 1 : 0),
                          itemBuilder: (context, indice) {
                            if (indice == _mensagens.length)
                              return Center(
                                child: TextButton.icon(
                                  onPressed: _buscando
                                      ? null
                                      : () => _historico(antigas: true),
                                  icon: const Icon(Icons.history_rounded),
                                  label: const Text(
                                    'Carregar mensagens anteriores',
                                  ),
                                ),
                              );
                            final item = _mensagens[indice];
                            return _Balao(
                              key: ValueKey(item['mensagemId']),
                              api: widget.api,
                              rota: widget.rota,
                              dados: item,
                              compartilhamento: _compartilhamento,
                              proprietaria: widget.proprietaria,
                              destaque:
                                  _noResultado &&
                                  item['mensagemId'] ==
                                      _pontoPesquisa?.mensagemId,
                              podeBloquear: _podeEditar && _livre,
                              exportar: _livre && item['numeroSequencial'] is int
                                  ? () {
                                      final numero = item['numeroSequencial'] as int;
                                      _abrir(ExportarConversaTela(
                                        tituloConversa: tituloConversa(_item),
                                        api: widget.api,
                                        rota: widget.rota,
                                        compartilhamento: _compartilhamento,
                                        trechoInicial: (numero, numero),
                                      ));
                                    }
                                  : null,
                              regenerar:
                                  _podeEnviar &&
                                      _livre &&
                                      identical(ultimaOriginal, item)
                                  ? () =>
                                        _regenerar(item['mensagemId'] as String)
                                  : null,
                            );
                          },
                        ),
                ),
                if (_erro != null || _aviso != null)
                  Padding(
                    padding: const EdgeInsets.fromLTRB(14, 4, 14, 4),
                    child: Aviso(_erro ?? _aviso!, erro: _erro != null),
                  ),
                if (_podeEnviar || (_abriu && _pedido != null))
                  _compositor()
                else if (_podeEditar && _pedido == null)
                  Padding(
                    padding: const EdgeInsets.fromLTRB(14, 4, 14, 14),
                    child: OutlinedButton.icon(
                      onPressed: _buscando ? null : _verModoGeracao,
                      icon: const Icon(Icons.science_outlined),
                      label: const Text('Consultar disponibilidade'),
                    ),
                  )
                else if (_abriu && !_noResultado)
                  Padding(
                    padding: const EdgeInsets.fromLTRB(16, 10, 16, 14),
                    child: Text(
                      _arquivada
                          ? 'Conversa arquivada'
                          : 'Conversa disponível para leitura',
                      style: TextStyle(
                        color: Theme.of(context).colorScheme.onSurfaceVariant,
                      ),
                    ),
                  ),
              ],
            ),
          ),
        ),
      ),
    );
  }

  Widget _compositor() => Padding(
    padding: const EdgeInsets.fromLTRB(14, 4, 14, 14),
    child: Card(
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Wrap(
              spacing: 8,
              runSpacing: 4,
              children: [
                TextButton.icon(
                  onPressed: _livre && !_buscando ? _verModoGeracao : null,
                  icon: const Icon(Icons.science_outlined, size: 16),
                  label: Text(_modoGeracao.rotulo),
                ),
                if (vozConversaDisponivel)
                  TextButton.icon(
                    onPressed: _podeEnviar && _livre && !_selecionandoAnexo ? _abrirVoz : null,
                    icon: const Icon(Icons.mic_none_rounded, size: 18),
                    label: const Text('Conversar por voz'),
                  ),
              ],
            ),
            const SizedBox(height: 8),
            if (_pedido case final _Pedido pedido) ...[
              if (_enviando) const LinearProgressIndicator(),
              if (!_enviando && pedido.modo != _modoGeracao)
                const Text('O modo mudou. Interrompa o envio para revisar o pedido.'),
              if (pedido.texto case final String texto) ...[
                const SizedBox(height: 8),
                Text(texto, maxLines: 2, overflow: TextOverflow.ellipsis),
              ],
              Wrap(
                spacing: 8,
                runSpacing: 4,
                children: [
                  if (!_enviando)
                    TextButton(
                      onPressed: _interrompendo ||
                              !_podeEnviar ||
                              pedido.modo != _modoGeracao
                          ? null
                          : () => _executar(pedido),
                      child: const Text('Retomar envio'),
                    ),
                  OutlinedButton(
                    onPressed: _interrompendo ? null : _interromper,
                    child: Text(
                      _interrompendo ? 'Interrompendo…' : 'Interromper',
                    ),
                  ),
                ],
              ),
            ] else ...[
              if (_anexo case final anexo?) ...[
                InputChip(
                  avatar: const Icon(Icons.attach_file_rounded),
                  label: Text(anexo.nome, overflow: TextOverflow.ellipsis),
                  deleteButtonTooltipMessage: 'Remover anexo',
                  onDeleted: _selecionandoAnexo ? null : () => setState(() => _anexo = null),
                ),
                Text(
                  _modoGeracao.simulacao
                      ? 'O arquivo ficará disponível para você no histórico, sujeito à cota da conta.'
                      : 'Remova o anexo para enviar o texto no modo real.',
                ),
              ],
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Expanded(
                    child: TextField(
                      controller: _texto,
                      minLines: 1,
                      maxLines: 5,
                      maxLength: _anexo == null ? 4000 : 3900,
                      enabled: _livre,
                      textInputAction: TextInputAction.newline,
                      decoration: const InputDecoration(
                        labelText: 'Mensagem',
                        alignLabelWithHint: true,
                      ),
                    ),
                  ),
                  if (_modoGeracao.simulacao)
                    IconButton(
                      tooltip: 'Anexar imagem ou PDF',
                      icon: const Icon(Icons.attach_file_rounded),
                      onPressed: _podeAnexar && _livre && !_selecionandoAnexo
                          ? _selecionarAnexo
                          : null,
                    ),
                  ValueListenableBuilder(
                    valueListenable: _texto,
                    builder: (context, valor, _) => IconButton.filled(
                      onPressed:
                          !_podeEnviar || !_livre || _enviando || _selecionandoAnexo ||
                          (_anexo != null && !_podeAnexar) ||
                          valor.text.trim().isEmpty ||
                          valor.text.trim().length > (_anexo == null ? 4000 : 3900)
                          ? null
                          : _enviar,
                      tooltip: 'Enviar mensagem',
                      icon: const Icon(Icons.send_rounded),
                    ),
                  ),
                ],
              ),
            ],
          ],
        ),
      ),
    ),
  );
}

class _ModoGeracaoTela extends StatefulWidget {
  const _ModoGeracaoTela({
    required this.api,
    required this.rota,
    required this.modo,
  });

  final ParallelMeApi api;
  final String rota;
  final _ModoGeracao modo;

  @override
  State<_ModoGeracaoTela> createState() => _ModoGeracaoTelaState();
}

class _ModoGeracaoTelaState extends State<_ModoGeracaoTela> {
  late _ModoGeracao _modo = widget.modo;
  bool _consultando = false;
  String? _erro;

  Future<void> _consultar() async {
    if (_consultando) return;
    setState(() {
      _consultando = true;
      _erro = null;
    });
    try {
      final resultado = objeto(
        await widget.api.consultar(
          rotaComCompartilhamento('${widget.rota}/mensagens', null, {
            'maisRecentes': 'true',
            'informarSimulacao': 'true',
          }),
        ),
      );
      if (!mounted) return;
      setState(() => _modo = _ModoGeracao.ler(resultado));
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _consultando = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Modo da conversa')),
    body: ColunaCentral(
      largura: 680,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(Icons.science_outlined, color: violeta, size: 34),
              const SizedBox(height: 12),
              Text(
                _modo.ativo ? _modo.rotulo : 'Envio indisponível',
                style: Theme.of(context).textTheme.headlineSmall,
              ),
              const SizedBox(height: 8),
              Text(_modo.descricao),
              if (_erro case final String erro) ...[
                const SizedBox(height: 12),
                Aviso(erro, erro: true),
              ],
            ],
          ),
        ),
        const SizedBox(height: 12),
        AcaoPrincipal(
          'Verificar na API',
          ocupado: _consultando,
          acao: _consultar,
        ),
      ],
    ),
  );
}

class _Balao extends StatelessWidget {
  const _Balao({
    super.key,
    required this.api,
    required this.rota,
    required this.dados,
    required this.compartilhamento,
    required this.proprietaria,
    required this.podeBloquear,
    this.destaque = false,
    this.regenerar,
    this.exportar,
  });

  final ParallelMeApi api;
  final String rota;
  final Dados dados;
  final String? compartilhamento;
  final bool proprietaria;
  final bool podeBloquear;
  final bool destaque;
  final VoidCallback? regenerar;
  final VoidCallback? exportar;

  String get _rotaAnexo =>
      '$rota/mensagens/${Uri.encodeComponent(dados['mensagemId'] as String)}/anexo';

  void _visualizarAnexo(BuildContext context, String nome) {
    Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _PreviaAnexoConversa(api: api, rota: _rotaAnexo, nome: nome),
      ),
    );
  }

  Future<void> _baixarAnexo(BuildContext context, String nome) =>
      _salvarAnexoConversa(context, api, _rotaAnexo, nome);

  @override
  Widget build(BuildContext context) {
    final resposta = dados['papel'] == 3;
    final cor = resposta ? violeta : ciano;
    final memorias = rotaComCompartilhamento(
      '$rota/mensagens/${dados['mensagemId']}/memorias',
      compartilhamento,
    );
    return Align(
      alignment: resposta ? Alignment.centerLeft : Alignment.centerRight,
      child: Container(
        constraints: const BoxConstraints(maxWidth: 690),
        margin: const EdgeInsets.only(bottom: 13),
        padding: const EdgeInsets.all(16),
        decoration: BoxDecoration(
          color: Color.alphaBlend(
            cor.withValues(alpha: .07),
            Theme.of(context).colorScheme.surface,
          ),
          borderRadius: BorderRadius.circular(19),
          border: Border.all(
            color: destaque ? ambarMissao : cor.withValues(alpha: .33),
          ),
        ),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            if (proprietaria && compartilhamento == null)
              if (dados['anexoNome'] case final String nome)
                Wrap(
                  spacing: 8,
                  children: [
                    if (!nome.endsWith('.pdf') || reproducaoNativaDisponivel)
                      TextButton.icon(
                        onPressed: () => _visualizarAnexo(context, nome),
                        icon: const Icon(Icons.visibility_outlined),
                        label: const Text('Visualizar anexo'),
                      ),
                    if (nome.endsWith('.pdf'))
                      TextButton.icon(
                        onPressed: () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => _TextoPdfConversa(
                              api: api,
                              rota: '$_rotaAnexo/texto',
                            ),
                          ),
                        ),
                        icon: const Icon(Icons.text_snippet_outlined),
                        label: const Text('Ler texto do PDF'),
                      ),
                    TextButton.icon(
                      onPressed: () => _baixarAnexo(context, nome),
                      icon: const Icon(Icons.download_outlined),
                      label: Text('Baixar $nome'),
                    ),
                  ],
                ),

            Wrap(
              spacing: 8,
              runSpacing: 4,
              crossAxisAlignment: WrapCrossAlignment.center,
              children: [
                Icon(
                  resposta
                      ? Icons.auto_awesome_outlined
                      : Icons.person_outline_rounded,
                  color: cor,
                  size: 17,
                ),
                Text(
                  resposta
                      ? 'Eu paralelo'
                      : proprietaria
                      ? 'Você'
                      : 'Autor da conversa',
                  style: TextStyle(
                    color: corEmSuperficie(context, cor),
                    fontWeight: FontWeight.w600,
                  ),
                ),
                if (dados['respostaOriginalId'] != null)
                  Text(
                    'Nova versão',
                    style: TextStyle(
                      color: Theme.of(context).colorScheme.onSurfaceVariant,
                    ),
                  ),
                if (destaque)
                  Text(
                    'Resultado da pesquisa',
                    style: TextStyle(
                      color: corEmSuperficie(context, ambarMissao),
                    ),
                  ),
              ],
            ),
            const SizedBox(height: 8),
            SelectableText(dados['conteudo'] as String),
            TextButton.icon(
              onPressed: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => _LerMensagemTela(
                    mensagem: dados,
                    proprietaria: proprietaria,
                  ),
                ),
              ),
              icon: const Icon(Icons.menu_book_outlined),
              label: const Text('Ler mensagem'),
            ),
            if (exportar != null)
              TextButton.icon(
                onPressed: exportar,
                icon: const Icon(Icons.download_outlined),
                label: const Text('Exportar esta mensagem'),
              ),
            if (resposta) ...[
              const SizedBox(height: 8),
              ChipsMemoriasResposta(
                api: api,
                rota: memorias,
                rotaConversa: rota,
                podeBloquear: podeBloquear,
              ),
              if (proprietaria && compartilhamento == null)
                TextButton.icon(
                  onPressed: () => abrirRelatoRespostaIa(
                    context,
                    api,
                    dados['mensagemId'] as String,
                  ),
                  icon: const Icon(Icons.flag_outlined),
                  label: const Text('Sinalizar resposta'),
                ),
              if (regenerar != null)
                TextButton.icon(
                  onPressed: regenerar,
                  icon: const Icon(Icons.replay_rounded),
                  label: const Text('Gerar outra versão'),
                ),
            ],
          ],
        ),
      ),
    );
  }
}
