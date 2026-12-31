import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'conversa_sala.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'exportar_conversa.dart';
import 'funcionalidades_usuario.dart';

part 'pastas_conversas.dart';

Future<Dados> _criarConversa(
  ParallelMeApi api,
  String rota,
  String usuarioId,
) async => {
  ...objeto(await api.gravar('POST', rota, {})),
  'iniciadaPorUsuarioId': usuarioId,
  'statusConversa': 1,
};

class PrepararConversaTela extends StatefulWidget {
  const PrepararConversaTela({
    super.key,
    required this.api,
    required this.vidaId,
    required this.vidaNome,
    required this.usuarioId,
    this.aoCriar,
  });

  final ParallelMeApi api;
  final String vidaId;
  final String vidaNome;
  final String usuarioId;
  final VoidCallback? aoCriar;

  @override
  State<PrepararConversaTela> createState() => _PrepararConversaTelaState();
}

class _PrepararConversaTelaState extends State<PrepararConversaTela> {
  static const _sugestoes = [
    (
      'Conhecer meu Eu Paralelo',
      'Como você descreveria um dia comum na sua vida?',
    ),
    (
      'Explorar uma escolha',
      'Que decisão mais mudou o caminho que você seguiu?',
    ),
    (
      'Imaginar um novo passo',
      'O que você faria primeiro se pudesse mudar algo na sua rotina?',
    ),
  ];

  final _pergunta = TextEditingController();
  bool _criando = false;
  String? _erro;

  @override
  void dispose() {
    _pergunta.dispose();
    super.dispose();
  }

  Future<void> _abrir() async {
    if (_criando) return;
    final rascunho = _pergunta.text.trim();
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar nova conversa',
      item: widget.vidaNome,
      efeito: 'A conversa será aberta em modo privado. Você poderá editar a pergunta antes de enviá-la.',
      confirmar: 'Abrir conversa',
      icone: Icons.forum_outlined,
      dados: [if (rascunho.isNotEmpty) ('Pergunta em rascunho', rascunho)],
    );
    if (!confirmou || !mounted || _criando) return;
    setState(() {
      _criando = true;
      _erro = null;
    });
    try {
      final rota = 'api/vidas/${widget.vidaId}/conversas';
      final conversa = await _criarConversa(widget.api, rota, widget.usuarioId);
      if (!mounted) return;
      widget.aoCriar?.call();
      Navigator.of(context).pushReplacement<void, void>(
        MaterialPageRoute(
          builder: (_) => ConversaSala(
            api: widget.api,
            rota: '$rota/${conversa['conversaId']}',
            item: conversa,
            proprietaria: true,
            edita: true,
            vidaNome: widget.vidaNome,
            rascunhoInicial: rascunho,
          ),
        ),
      );
    } catch (erro) {
      if (mounted) {
        setState(() {
          _criando = false;
          _erro = erroVisivel(erro);
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_criando,
    child: Scaffold(
      appBar: AppBar(title: const Text('Preparar conversa')),
      body: ColunaCentral(
        largura: 720,
        children: [
          Text(widget.vidaNome, style: Theme.of(context).textTheme.labelLarge),
          const SizedBox(height: 8),
          Text(
            'O que você perguntaria ao seu Eu Paralelo?',
            style: Theme.of(context).textTheme.headlineSmall,
          ),
          const SizedBox(height: 12),
          const Aviso(
            'A pergunta vai para o campo de mensagem. Você decide quando enviar na conversa.',
          ),
          const SizedBox(height: 14),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              for (final (titulo, texto) in _sugestoes)
                OutlinedButton(
                  onPressed: _criando
                      ? null
                      : () => _pergunta.value = TextEditingValue(
                          text: texto,
                          selection: TextSelection.collapsed(
                            offset: texto.length,
                          ),
                        ),
                  child: Text(titulo),
                ),
            ],
          ),
          const SizedBox(height: 16),
          TextField(
            controller: _pergunta,
            enabled: !_criando,
            maxLength: 4000,
            minLines: 3,
            maxLines: 7,
            decoration: const InputDecoration(
              labelText: 'Pergunta inicial (opcional)',
            ),
          ),
          if (_erro case final String erro) ...[
            Aviso(erro, erro: true),
            const SizedBox(height: 12),
          ],
          AcaoPrincipal('Abrir conversa', ocupado: _criando, acao: _abrir),
          const SizedBox(height: 8),
          TextButton(
            onPressed: _criando
                ? null
                : () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => ConversasTela(
                        api: widget.api,
                        vidaId: widget.vidaId,
                        vidaNome: widget.vidaNome,
                        usuarioId: widget.usuarioId,
                        edita: true,
                      ),
                    ),
                  ),
            child: const Text('Ver conversas existentes'),
          ),
        ],
      ),
    ),
  );
}

class ConversasTela extends StatefulWidget {
  const ConversasTela({
    super.key,
    required this.api,
    required this.vidaId,
    required this.vidaNome,
    required this.usuarioId,
    required this.edita,
    this.arquivadas = false,
  });

  final ParallelMeApi api;
  final String vidaId;
  final String vidaNome;
  final String usuarioId;
  final bool edita;
  final bool arquivadas;

  @override
  State<ConversasTela> createState() => _ConversasTelaState();
}

class _ConversasTelaState extends State<ConversasTela> {
  String get _rota => 'api/vidas/${widget.vidaId}/conversas';
  Dados? _pasta;

  Future<void> _pastas() async {
    final escolha = await Navigator.of(context).push<Dados>(
      MaterialPageRoute(
        builder: (_) =>
            _PastasConversas(api: widget.api, rota: '$_rota/pastas'),
      ),
    );
    if (mounted)
      setState(() {
        _pasta = escolha?['pastaId'] == null ? null : escolha;
        _versao++;
      });
  }

  Future<void> _mover(Dados conversa) async {
    final escolha = await Navigator.of(context).push<Dados>(
      MaterialPageRoute(
        builder: (_) => _PastasConversas(
          api: widget.api,
          rota: '$_rota/pastas',
          mover: true,
        ),
      ),
    );
    if (!mounted || escolha == null) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar pasta da conversa',
      item: conversa['titulo'] as String? ?? 'Conversa selecionada',
      efeito: 'A localização da conversa será atualizada na sua organização pessoal.',
      confirmar: 'Aplicar pasta',
      icone: Icons.drive_file_move_outlined,
      dados: [('Destino', escolha['nome'] as String? ?? 'Sem pasta')],
    );
    if (!confirmou || !mounted) return;
    final rota = Uri.parse("$_rota/${conversa['conversaId']}/pasta");
    final compartilhamento = conversa['compartilhamentoId'] as String?;
    final caminho = compartilhamento == null
        ? rota.toString()
        : rota
              .replace(
                queryParameters: {'compartilhamentoId': compartilhamento},
              )
              .toString();
    try {
      if (escolha['pastaId'] == null) {
        await widget.api.excluir(caminho);
      } else {
        await widget.api.gravar('PUT', caminho, {
          'pastaId': escolha['pastaId'],
        });
      }
      if (mounted)
        setState(() {
          _erro = null;
          _versao++;
        });
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    }
  }

  String get _rotaLista => Uri(
    path: _rota,
    queryParameters: {
      'arquivadas': '${widget.arquivadas}',
      if (_somenteFavoritas) 'somenteFavoritas': 'true',
      if (_pasta?['pastaId'] case final String id) 'pastaId': id,
    },
  ).toString();

  bool _somenteFavoritas = false;
  bool _criando = false;
  int _versao = 0;
  String? _erro;

  Future<void> _criar() async {
    if (_criando) return;
    setState(() {
      _criando = true;
      _erro = null;
    });
    try {
      final nova = await _criarConversa(widget.api, _rota, widget.usuarioId);
      if (mounted) await _abrir(nova);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _criando = false);
    }
  }

  Future<void> _abrir(Dados item) async {
    final compartilhamento = item['compartilhamentoId'] as String?;
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => ConversaSala(
          api: widget.api,
          rota: '$_rota/${item['conversaId']}',
          item: item,
          proprietaria:
              compartilhamento == null &&
              item['iniciadaPorUsuarioId'] == widget.usuarioId,
          edita: widget.edita,
          vidaNome: widget.vidaNome,
        ),
      ),
    );
    if (mounted) setState(() => _versao++);
  }

  bool _podeExportar(Dados item) =>
      item['compartilhamentoId'] == null &&
      item['iniciadaPorUsuarioId'] == widget.usuarioId;

  void _exportar(Dados item) {
    Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => ExportarConversaTela(
          api: widget.api,
          rota: '$_rota/${item['conversaId']}',
          tituloConversa: tituloConversa(item),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(widget.arquivadas ? 'Conversas arquivadas' : 'Conversas com IA'),
      actions: [
        if (!widget.arquivadas)
          IconButton(
            tooltip: 'Conversas arquivadas',
            icon: const Icon(Icons.archive_outlined),
            onPressed: () async {
              await Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => ConversasTela(
                    api: widget.api,
                    vidaId: widget.vidaId,
                    vidaNome: widget.vidaNome,
                    usuarioId: widget.usuarioId,
                    edita: widget.edita,
                    arquivadas: true,
                  ),
                ),
              );
              if (mounted) setState(() => _versao++);
            },
          ),
        IconButton(
          icon: const Icon(Icons.share_outlined),
          tooltip: 'Compartilhamentos',
          onPressed: () async {
            await Navigator.of(context).push<void>(
              MaterialPageRoute(
                builder: (_) => CompartilhamentosUsuarioTela(
                  api: widget.api,
                  rotaConversas: _rota,
                  abrirConversa: _abrir,
                ),
              ),
            );
            if (mounted) setState(() => _versao++);
          },
        ),
        IconButton(
          onPressed: _pastas,
          tooltip: 'Pastas pessoais',
          icon: const Icon(Icons.folder_outlined),
        ),
      ],
    ),
    body: ListaPaginada(
      api: widget.api,
      rota: _rotaLista,
      versao: _versao,
      vazia: switch ((widget.arquivadas, _somenteFavoritas)) {
        (true, true) => 'Nenhuma conversa arquivada entre as favoritas.',
        (true, false) => 'Nenhuma conversa arquivada.',
        (false, true) => 'Nenhuma conversa ativa entre as favoritas.',
        (false, false) => 'Ainda não há conversas ativas nesta realidade.',
      },
      cabecalho: [
        if (_pasta case final Dados pasta)
          Align(
            alignment: Alignment.centerLeft,
            child: InputChip(
              label: Text(pasta['nome'] as String),
              avatar: const Icon(Icons.folder_outlined),
              onDeleted: () => setState(() => _pasta = null),
              deleteButtonTooltipMessage: 'Limpar filtro de pasta',
            ),
          ),
        ClipRRect(
          borderRadius: BorderRadius.circular(24),
          child: Stack(
            children: [
              const Positioned.fill(
                child: ArteOrbital(alinhamento: Alignment(.8, -.25)),
              ),
              const Positioned.fill(
                child: DecoratedBox(
                  decoration: BoxDecoration(
                    gradient: LinearGradient(
                      colors: [Color(0xF6030612), Color(0x70030612)],
                    ),
                  ),
                ),
              ),
              Container(
                padding: const EdgeInsets.all(26),
                width: double.infinity,
                decoration: BoxDecoration(
                  border: Border.all(color: borda),
                  borderRadius: BorderRadius.circular(24),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(widget.vidaNome, style: const TextStyle(color: ciano)),
                    const SizedBox(height: 8),
                    Text(
                      widget.arquivadas ? 'Arquivo de conversas' : 'Seu eu paralelo',
                      style: Theme.of(context).textTheme.headlineMedium
                          ?.copyWith(color: const Color(0xFFEEF4FF)),
                    ),
                    const SizedBox(height: 10),
                    Text(
                      widget.arquivadas
                          ? 'Consulte o histórico ou desarquive uma conversa própria.'
                          : 'Retome uma conversa ou abra um novo diálogo.',
                      style: const TextStyle(color: Color(0xFFEEF4FF)),
                    ),
                    if (widget.edita && !widget.arquivadas) ...[
                      const SizedBox(height: 16),
                      FilledButton.icon(
                        onPressed: _criando ? null : _criar,
                        icon: const Icon(Icons.add_comment_outlined),
                        label: Text(
                          _criando ? 'Abrindo conversa…' : 'Nova conversa',
                        ),
                      ),
                    ],
                  ],
                ),
              ),
            ],
          ),
        ),
        const SizedBox(height: 16),
        if (_erro != null) ...[
          Aviso(_erro!, erro: true),
          const SizedBox(height: 14),
        ],
        Align(
          alignment: Alignment.centerLeft,
          child: FilterChip(
            avatar: const Icon(Icons.star_outline_rounded),
            label: const Text('Favoritas'),
            selected: _somenteFavoritas,
            onSelected: (valor) => setState(() => _somenteFavoritas = valor),
          ),
        ),
        const SizedBox(height: 14),
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: Card(
                child: ListTile(
                  leading: const Icon(Icons.forum_outlined, color: violeta),
                  title: Text(
                    tituloConversa(item),
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                  ),
                  subtitle: Text(
                    [
                      rotuloAcessoConversa(item),
                      if (item['dataReferencia'] case final String data)
                        horarioFormatado(context, data),
                    ].join(' · '),
                  ),
                  trailing: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      if (_podeExportar(item))
                        IconButton(
                          tooltip: 'Exportar conversa',
                          icon: const Icon(Icons.download_outlined),
                          onPressed: _criando ? null : () => _exportar(item),
                        ),
                      IconButton(
                        tooltip: 'Organizar em pasta',
                        icon: Icon(
                          item['favorita'] == true
                              ? Icons.star_rounded
                              : Icons.drive_file_move_outlined,
                          color: item['favorita'] == true ? ambarMissao : mutado,
                        ),
                        onPressed: _criando ? null : () => _mover(item),
                      ),
                    ],
                  ),
                  onTap: _criando ? null : () => _abrir(item),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}
