part of 'registros_vida.dart';

class SugestoesMemoriaTela extends StatefulWidget {
  const SugestoesMemoriaTela({
    super.key,
    required this.api,
    required this.rotaMemorias,
  });
  final ParallelMeApi api;
  final String rotaMemorias;

  @override
  State<SugestoesMemoriaTela> createState() => _SugestoesMemoriaTelaState();
}

class _SugestoesMemoriaTelaState extends State<SugestoesMemoriaTela> {
  int _versao = 0;
  String get _rota => '${widget.rotaMemorias}/sugestoes';

  Future<void> _abrir(Dados item) async {
    final id = Uri.encodeComponent(item['sugestaoMemoriaId'] as String);
    final decidiu = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _RevisarSugestaoMemoria(
          api: widget.api,
          rota: '$_rota/$id/decisao',
          item: item,
        ),
      ),
    );
    if (mounted && decidiu == true) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Sugestões de memória'),
      actions: [
        IconButton(
          onPressed: () => setState(() => _versao++),
          icon: const Icon(Icons.refresh_rounded),
          tooltip: 'Atualizar sugestões',
        ),
      ],
    ),
    body: ListaPaginada(
      api: widget.api,
      rota: _rota,
      tamanhoPagina: 20,
      versao: _versao,
      vazia: 'Você não tem sugestões pendentes nesta realidade.',
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                leading: const Icon(Icons.auto_awesome_outlined, color: ciano),
                title: Text(item['tituloSugerido'] as String),
                subtitle: Text(
                  horarioFormatado(context, item['dataCriacao'] as String),
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrir(item),
              ),
            ),
        ],
      ),
    ),
  );
}

class _RevisarSugestaoMemoria extends StatefulWidget {
  const _RevisarSugestaoMemoria({
    required this.api,
    required this.rota,
    required this.item,
  });
  final ParallelMeApi api;
  final String rota;
  final Dados item;

  @override
  State<_RevisarSugestaoMemoria> createState() =>
      _RevisarSugestaoMemoriaState();
}

class _RevisarSugestaoMemoriaState extends State<_RevisarSugestaoMemoria> {
  int? _classificacao;
  bool _ocupado = false;
  String? _erro;

  Future<void> _aprovar() async {
    final classificacao = _classificacao;
    if (classificacao == null || _ocupado) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar memória gerada de sugestão',
      item: widget.item['tituloSugerido'] as String,
      efeito: 'A sugestão será salva como uma memória privada na realidade.',
      confirmar: 'Criar memória privada',
      icone: Icons.lock_outline,
      dados: [('Classificação', classificacoesNarrativas[classificacao] ?? '')],
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('POST', widget.rota, {
        'aprovar': true,
        'classificacao': classificacao,
      });
      if (!mounted) return;
      await mostrarFinalizacaoFluxo(
        context,
        titulo: 'Memória privada criada',
        resumo: 'A memória foi salva na realidade com visibilidade privada.',
        voltar: 'Voltar às sugestões',
        detalhes: [('Memória', widget.item['tituloSugerido'] as String)],
      );
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted) setState(() => _erro = _erroSugestaoMemoria(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _rejeitar() async {
    final rejeitou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _RejeitarSugestaoMemoria(
          api: widget.api,
          rota: widget.rota,
          titulo: widget.item['tituloSugerido'] as String,
        ),
      ),
    );
    if (mounted && rejeitou == true) Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: const Text('Revisar sugestão de memória')),
      body: ColunaCentral(
        largura: 720,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  widget.item['tituloSugerido'] as String,
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                const SizedBox(height: 10),
                SelectableText(widget.item['conteudoSugerido'] as String),
                if (const {
                      1: 'Baixa',
                      2: 'Média',
                      3: 'Alta',
                    }[widget.item['importanciaSugerida']]
                    case final String importancia)
                  Text('Importância sugerida: $importancia'),
              ],
            ),
          ),
          const SizedBox(height: 12),
          const Aviso(
            'Ao aprovar, a sugestão vira uma memória privada nesta realidade.',
          ),
          const SizedBox(height: 12),
          DropdownButtonFormField<int>(
            initialValue: _classificacao,
            isExpanded: true,
            decoration: const InputDecoration(
              labelText: 'Classificação da memória',
            ),
            items: [
              for (final tipo in classificacoesNarrativas.entries)
                DropdownMenuItem(value: tipo.key, child: Text(tipo.value)),
            ],
            onChanged: _ocupado
                ? null
                : (valor) => setState(() => _classificacao = valor),
          ),
          const SizedBox(height: 12),
          if (_erro case final String erro) Aviso(erro, erro: true),
          FilledButton(
            onPressed: _ocupado || _classificacao == null ? null : _aprovar,
            child: Text(_ocupado ? 'Aprovando…' : 'Aprovar sugestão'),
          ),
          TextButton(
            onPressed: _ocupado ? null : _rejeitar,
            child: const Text('Rejeitar sugestão'),
          ),
        ],
      ),
    ),
  );
}

class _RejeitarSugestaoMemoria extends StatefulWidget {
  const _RejeitarSugestaoMemoria({
    required this.api,
    required this.rota,
    required this.titulo,
  });
  final ParallelMeApi api;
  final String rota;
  final String titulo;

  @override
  State<_RejeitarSugestaoMemoria> createState() =>
      _RejeitarSugestaoMemoriaState();
}

class _RejeitarSugestaoMemoriaState extends State<_RejeitarSugestaoMemoria> {
  final _motivo = TextEditingController();
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _motivo.dispose();
    super.dispose();
  }

  Future<void> _confirmar() async {
    if (_ocupado) return;
    final motivo = _motivo.text.trim();
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar rejeição da sugestão',
      item: widget.titulo,
      efeito: 'A sugestão será rejeitada e não será convertida em memória.',
      confirmar: 'Rejeitar sugestão',
      icone: Icons.cancel_outlined,
      dados: [if (motivo.isNotEmpty) ('Motivo', motivo)],
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('POST', widget.rota, {
        'aprovar': false,
        if (motivo.isNotEmpty) 'motivoRejeicao': motivo,
      });
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted) setState(() => _erro = _erroSugestaoMemoria(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: const Text('Rejeitar sugestão')),
      body: ColunaCentral(
        largura: 680,
        children: [
          Text(widget.titulo, style: Theme.of(context).textTheme.titleLarge),
          const SizedBox(height: 8),
          const Aviso('A sugestão sairá da lista de revisão.'),
          const SizedBox(height: 12),
          TextField(
            controller: _motivo,
            enabled: !_ocupado,
            maxLength: 500,
            maxLines: 4,
            decoration: const InputDecoration(labelText: 'Motivo (opcional)'),
          ),
          if (_erro case final String erro) Aviso(erro, erro: true),
          AcaoPrincipal(
            'Confirmar rejeição',
            ocupado: _ocupado,
            acao: _confirmar,
          ),
        ],
      ),
    ),
  );
}

String _erroSugestaoMemoria(Object erro) =>
    erro is ApiFalha && (erro.status == 404 || erro.status == 409)
    ? 'A sugestão saiu da lista ou a realidade mudou. Volte e atualize as sugestões.'
    : erroVisivel(erro);
