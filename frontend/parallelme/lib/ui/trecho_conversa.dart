part of 'exportar_conversa.dart';

String _rotuloTrecho((int, int) trecho) => trecho.$1 == trecho.$2
    ? 'Mensagem ${trecho.$1}'
    : 'Mensagens ${trecho.$1} a ${trecho.$2}';

class _TrechoConversaTela extends StatefulWidget {
  const _TrechoConversaTela({
    required this.api,
    required this.rota,
    required this.compartilhamento,
    required this.inicial,
  });

  final ParallelMeApi api;
  final String rota;
  final String? compartilhamento;
  final (int, int)? inicial;

  @override
  State<_TrechoConversaTela> createState() => _TrechoConversaTelaState();
}

class _TrechoConversaTelaState extends State<_TrechoConversaTela> {
  late int? _inicio = widget.inicial?.$1;
  late int? _fim = widget.inicial?.$2;
  String? _erro;

  void _confirmar() {
    final inicio = _inicio;
    final fim = _fim;
    if (inicio == null || fim == null) return;
    if (inicio > fim) {
      setState(() => _erro = 'Escolha um início anterior ou igual ao fim.');
      return;
    }
    Navigator.of(context).pop((inicio, fim));
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Escolher trecho da conversa')),
    bottomNavigationBar: SafeArea(
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Wrap(
          alignment: WrapAlignment.center,
          crossAxisAlignment: WrapCrossAlignment.center,
          spacing: 12,
          runSpacing: 8,
          children: [
            Text('Início: ${_inicio ?? '—'} · Fim: ${_fim ?? '—'}'),
            if (_erro case final String erro) Aviso(erro, erro: true),
            FilledButton(
              onPressed: _inicio != null && _fim != null ? _confirmar : null,
              child: const Text('Usar trecho'),
            ),
          ],
        ),
      ),
    ),
    body: ListaPaginada(
      api: widget.api,
      rota: Uri(
        path: '${widget.rota}/mensagens',
        queryParameters: {
          'maisRecentes': 'true',
          if (widget.compartilhamento case final String id)
            'compartilhamentoId': id,
        },
      ).toString(),
      vazia: 'Nenhuma mensagem disponível para exportar.',
      cabecalho: const [
        Aviso(
          'Marque a mensagem inicial e a final. Para exportar só uma, marque a mesma nos dois limites.',
        ),
        SizedBox(height: 10),
      ],
      montar: (mensagens) => Column(
        children: [
          for (final item in mensagens)
            if (item['numeroSequencial'] case final int numero when numero > 0)
              Card(
                child: Padding(
                  padding: const EdgeInsets.all(12),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        'Mensagem $numero · ${item['papel'] == 3 ? 'IA' : 'Pessoa'}',
                        style: Theme.of(context).textTheme.titleMedium,
                      ),
                      if (item['dataCriacao'] case final String data)
                        Text(horarioFormatado(context, data)),
                      if (item['conteudo'] case final String texto)
                        Text(
                          texto,
                          maxLines: 3,
                          overflow: TextOverflow.ellipsis,
                        ),
                      Wrap(
                        spacing: 8,
                        children: [
                          ChoiceChip(
                            label: Text('Início na mensagem $numero'),
                            selected: _inicio == numero,
                            onSelected: (ativo) => setState(() {
                              _inicio = ativo ? numero : null;
                              _erro = null;
                            }),
                          ),
                          ChoiceChip(
                            label: Text('Fim na mensagem $numero'),
                            selected: _fim == numero,
                            onSelected: (ativo) => setState(() {
                              _fim = ativo ? numero : null;
                              _erro = null;
                            }),
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
              ),
        ],
      ),
    ),
  );
}

class _PreviaExportacaoConversa extends StatefulWidget {
  const _PreviaExportacaoConversa({
    required this.texto,
    required this.formato,
    required this.trecho,
    required this.salvar,
  });

  final String texto;
  final String formato;
  final (int, int)? trecho;
  final Future<void> Function(BuildContext) salvar;

  @override
  State<_PreviaExportacaoConversa> createState() =>
      _PreviaExportacaoConversaState();
}

class _PreviaExportacaoConversaState extends State<_PreviaExportacaoConversa> {
  bool _ocupado = false;
  String? _erro;

  Future<void> _salvar() async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.salvar(context);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Prévia da exportação'),
      actions: [
        IconButton(
          tooltip: 'Salvar arquivo visualizado',
          onPressed: _ocupado ? null : _salvar,
          icon: const Icon(Icons.download_outlined),
        ),
      ],
    ),
    body: ColunaCentral(
      largura: 880,
      children: [
        Text(
          widget.trecho == null
              ? 'Conversa completa'
              : _rotuloTrecho(widget.trecho!),
          style: Theme.of(context).textTheme.titleMedium,
        ),
        const SizedBox(height: 12),
        if (_erro case final String erro) Aviso(erro, erro: true),
        PainelCosmos(
          child: SelectableText(
            widget.texto,
            style: widget.formato == 'md'
                ? Theme.of(context).textTheme.bodyMedium
                      ?.copyWith(fontFamily: 'monospace')
                : null,
          ),
        ),
      ],
    ),
  );
}
