part of 'conversas.dart';

class _PastasConversas extends StatefulWidget {
  const _PastasConversas({
    required this.api,
    required this.rota,
    this.mover = false,
  });
  final ParallelMeApi api;
  final String rota;
  final bool mover;

  @override
  State<_PastasConversas> createState() => _PastasConversasState();
}

class _PastasConversasState extends State<_PastasConversas> {
  int _versao = 0;
  bool _ocupado = false;
  String? _erro;

  Future<void> _gravar(Future<Object?> Function() executar) async {
    if (!mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await executar();
      if (mounted) setState(() => _versao++);
    } catch (erro) {
      if (mounted)
        setState(
          () => _erro = erro is ApiFalha && erro.status == 409
              ? 'O nome da pasta já está em uso ou a alteração está indisponível.'
              : erroVisivel(erro),
        );
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _editar([Dados? pasta]) async {
    final nome = await showDialog<String>(
      context: context,
      builder: (_) => _NomePasta(nome: pasta?['nome'] as String?),
    );
    if (nome == null) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar nome da pasta',
      item: nome,
      efeito: 'O nome será usado na lista de pastas pessoais de conversas.',
      confirmar: 'Salvar pasta',
      icone: Icons.folder_outlined,
    );
    if (!confirmou || !mounted) return;
    await _gravar(
      () => widget.api.gravar(
        pasta == null ? 'POST' : 'PUT',
        pasta == null ? widget.rota : "${widget.rota}/${pasta['pastaId']}",
        {'nome': nome},
      ),
    );
  }

  Future<void> _excluir(Dados pasta) async {
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar exclusão da pasta',
      item: pasta['nome'] as String,
      efeito: 'As conversas continuarão na lista geral.',
      confirmar: 'Excluir pasta',
      icone: Icons.folder_outlined,
    );
    if (!confirmou || !mounted) return;
    await _gravar(
      () => widget.api.excluir("${widget.rota}/${pasta['pastaId']}"),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(widget.mover ? 'Mover conversa' : 'Pastas pessoais'),
    ),
    body: ListaPaginada(
      api: widget.api,
      rota: widget.rota,
      versao: _versao,
      vazia: 'Nenhuma pasta criada.',
      cabecalho: [
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            FilledButton.icon(
              onPressed: _ocupado ? null : () => _editar(),
              icon: const Icon(Icons.create_new_folder_outlined),
              label: const Text('Nova pasta'),
            ),
            TextButton(
              onPressed: _ocupado
                  ? null
                  : () => Navigator.of(context).pop(<String, dynamic>{}),
              child: Text(
                widget.mover ? 'Remover da pasta' : 'Ver todas as conversas',
              ),
            ),
          ],
        ),
        if (_ocupado) const LinearProgressIndicator(),
        if (_erro != null) Aviso(_erro!, erro: true),
        const SizedBox(height: 12),
      ],
      montar: (pastas) => Column(
        children: [
          for (final pasta in pastas)
            Card(
              child: ListTile(
                leading: const Icon(Icons.folder_outlined, color: ciano),
                title: Text(pasta['nome'] as String),
                onTap: _ocupado ? null : () => Navigator.of(context).pop(pasta),
                trailing: widget.mover
                    ? const Icon(Icons.chevron_right_rounded)
                    : PopupMenuButton<String>(
                        enabled: !_ocupado,
                        tooltip: 'Opções da pasta',
                        onSelected: (acao) {
                          if (acao == 'renomear') {
                            _editar(pasta);
                          } else {
                            _excluir(pasta);
                          }
                        },
                        itemBuilder: (_) => const [
                          PopupMenuItem(
                            value: 'renomear',
                            child: Text('Renomear'),
                          ),
                          PopupMenuItem(
                            value: 'excluir',
                            child: Text('Excluir'),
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

class _NomePasta extends StatefulWidget {
  const _NomePasta({this.nome});
  final String? nome;

  @override
  State<_NomePasta> createState() => _NomePastaState();
}

class _NomePastaState extends State<_NomePasta> {
  late final _nome = TextEditingController(text: widget.nome);
  final _form = GlobalKey<FormState>();

  @override
  void dispose() {
    _nome.dispose();
    super.dispose();
  }

  void _confirmar() {
    if (_form.currentState!.validate())
      Navigator.of(context).pop(_nome.text.trim());
  }

  @override
  Widget build(BuildContext context) => AlertDialog(
    title: Text(widget.nome == null ? 'Nova pasta' : 'Renomear pasta'),
    content: Form(
      key: _form,
      child: TextFormField(
        controller: _nome,
        autofocus: true,
        maxLength: 100,
        decoration: const InputDecoration(labelText: 'Nome da pasta'),
        validator: (texto) =>
            texto == null || texto.trim().isEmpty ? 'Informe o nome.' : null,
        onFieldSubmitted: (_) => _confirmar(),
      ),
    ),
    actions: [
      TextButton(
        onPressed: () => Navigator.of(context).pop(),
        child: const Text('Voltar'),
      ),
      FilledButton(onPressed: _confirmar, child: const Text('Salvar')),
    ],
  );
}
