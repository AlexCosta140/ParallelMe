part of 'funcionalidades_usuario.dart';

class _EditarPublicoConversaTela extends StatefulWidget {
  const _EditarPublicoConversaTela({
    required this.api,
    required this.rota,
    required this.envio,
  });

  final ParallelMeApi api;
  final String rota;
  final Dados envio;

  @override
  State<_EditarPublicoConversaTela> createState() =>
      _EditarPublicoConversaTelaState();
}

class _EditarPublicoConversaTelaState
    extends State<_EditarPublicoConversaTela> {
  static const _limite = 50;
  late Future<Map<String, String>> _carregamento = _carregar();
  late bool _todos = widget.envio['escopo'] == 1;
  Map<String, String>? _selecao;
  bool _ocupado = false;
  bool _conflito = false;
  String? _erro;

  Future<Map<String, String>> _carregar() async {
    if (widget.envio['escopo'] == 1) return {};
    final selecionados = <String, String>{};
    for (var pagina = 1; pagina <= 2; pagina++) {
      final itens = await widget.api.listar(
        '${widget.rota}/destinatarios?pagina=$pagina',
      );
      for (final pessoa in itens) {
        selecionados[pessoa['usuarioId'] as String] = pessoa['nome'] as String;
      }
      if (itens.length < 30) break;
    }
    return selecionados;
  }

  Future<void> _revisar(Map<String, String> selecao) async {
    if (_ocupado || _conflito || (!_todos && selecao.isEmpty)) return;
    final todos = _todos;
    final destinatarios = Map.of(selecao);
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final confirmou = await revisarAcao(
        context,
        titulo: 'Revisar novo público',
        item: widget.envio['titulo'] as String? ?? 'Conversa compartilhada',
        efeito: 'A confirmação substitui o público deste envio.',
        confirmar: 'Confirmar novo público',
        icone: Icons.groups_outlined,
        dados: [
          ('Público anterior', _escopo(widget.envio['escopo'])),
          ('Novo público', _escopo(todos ? 1 : 2)),
          if (!todos) ('Destinatários', destinatarios.values.join('\n')),
        ],
      );
      if (!confirmou || !mounted) return;
      await widget.api.gravar('PUT', '${widget.rota}/publico', {
        'versaoPublico': widget.envio['versaoPublico'],
        'escopo': todos ? 1 : 2,
        'destinatarios': todos ? <String>[] : destinatarios.keys.toList(),
      });
      if (!mounted) return;
      ScaffoldMessenger.of(context)
          .showSnackBar(const SnackBar(content: Text('Público atualizado.')));
      Navigator.of(context).pop(true);
    } catch (erro) {
      if (!mounted) return;
      setState(() {
        _conflito = erro is ApiFalha && erro.status == 409;
        _erro = _conflito
            ? 'O envio mudou. Volte e atualize os detalhes antes de editar novamente.'
            : erroVisivel(erro);
      });
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: const Text('Editar público do envio')),
      body: Leitura(
        futuro: _carregamento,
        recarregar: () => setState(() => _carregamento = _carregar()),
        montar: (dados) {
          final selecao = _selecao ??= Map.of(dados);
          final cabecalho = [
            SwitchListTile(
              title: const Text('Todos os participantes da realidade'),
              value: _todos,
              onChanged: _ocupado || _conflito
                  ? null
                  : (valor) => setState(() => _todos = valor),
            ),
            if (!_todos)
              Text('${selecao.length} de $_limite pessoas selecionadas'),
            if (_erro case final String erro) Aviso(erro, erro: true),
            const SizedBox(height: 8),
            AcaoPrincipal(
              'Revisar novo público',
              ocupado: _ocupado,
              acao: _conflito || (!_todos && selecao.isEmpty)
                  ? null
                  : () => _revisar(selecao),
            ),
            const SizedBox(height: 12),
          ];
          if (_todos) return ColunaCentral(largura: 700, children: cabecalho);
          return ListaPaginada(
            api: widget.api,
            rota: '${widget.rota}/candidatos',
            vazia: 'Nenhuma pessoa elegível para este envio.',
            cabecalho: [
              ...cabecalho,
              if (selecao.isNotEmpty)
                Wrap(
                  spacing: 6,
                  runSpacing: 6,
                  children: [
                    for (final escolhido in selecao.entries)
                      InputChip(
                        label: Text(escolhido.value),
                        deleteButtonTooltipMessage: 'Remover da seleção',
                        onDeleted: _ocupado || _conflito
                            ? null
                            : () =>
                                  setState(() => selecao.remove(escolhido.key)),
                      ),
                  ],
                ),
            ],
            montar: (pessoas) => Column(
              children: [
                for (final pessoa in pessoas)
                  CheckboxListTile(
                    title: Text(pessoa['nome'] as String),
                    value: selecao.containsKey(pessoa['usuarioId']),
                    onChanged:
                        _ocupado ||
                            _conflito ||
                            (selecao.length >= _limite &&
                                !selecao.containsKey(pessoa['usuarioId']))
                        ? null
                        : (marcada) => setState(() {
                            final id = pessoa['usuarioId'] as String;
                            if (marcada == true) {
                              selecao[id] = pessoa['nome'] as String;
                            } else {
                              selecao.remove(id);
                            }
                          }),
                  ),
              ],
            ),
          );
        },
      ),
    ),
  );
}
