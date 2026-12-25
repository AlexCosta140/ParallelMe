part of 'conversa_sala.dart';

class _EditarTituloConversaTela extends StatefulWidget {
  const _EditarTituloConversaTela({
    required this.api,
    required this.rota,
    required this.titulo,
    required this.sugerido,
  });

  final ParallelMeApi api;
  final String rota;
  final String? titulo;
  final String? sugerido;

  @override
  State<_EditarTituloConversaTela> createState() =>
      _EditarTituloConversaTelaState();
}

class _EditarTituloConversaTelaState extends State<_EditarTituloConversaTela> {
  late final _titulo = TextEditingController(
    text: widget.titulo ?? widget.sugerido ?? '',
  );
  bool _ocupada = false;
  String? _erro;

  @override
  void dispose() {
    _titulo.dispose();
    super.dispose();
  }

  Future<void> _salvar() async {
    if (_ocupada) return;
    final titulo = _titulo.text.trim();
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar título da conversa',
      item: titulo.isEmpty ? 'Título automático' : titulo,
      efeito: 'O título exibido na lista de conversas será atualizado.',
      confirmar: 'Salvar título',
      icone: Icons.title_rounded,
    );
    if (!confirmou || !mounted || _ocupada) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('PUT', '${widget.rota}/titulo', {
        'titulo': titulo.isEmpty ? null : titulo,
      });
      if (mounted) Navigator.of(context).pop(titulo);
    } catch (erro) {
      if (mounted) {
        setState(() {
          _ocupada = false;
          _erro = erroVisivel(erro);
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupada,
    child: Scaffold(
      appBar: AppBar(title: const Text('Renomear conversa')),
      body: ColunaCentral(
        largura: 650,
        children: [
          TextField(
            controller: _titulo,
            enabled: !_ocupada,
            maxLength: 200,
            textInputAction: TextInputAction.done,
            onSubmitted: (_) => _salvar(),
            decoration: const InputDecoration(
              labelText: 'Título',
              helperText: 'Deixe em branco para remover o título.',
            ),
          ),
          if (_erro case final String erro) ...[
            const SizedBox(height: 12),
            Aviso(erro, erro: true),
          ],
          const SizedBox(height: 12),
          AcaoPrincipal('Salvar título', ocupado: _ocupada, acao: _salvar),
        ],
      ),
    ),
  );
}

class _CategoriaConversaTela extends StatefulWidget {
  const _CategoriaConversaTela({
    required this.api,
    required this.rota,
    required this.rotaCategorias,
    required this.atual,
  });

  final ParallelMeApi api;
  final String rota;
  final String rotaCategorias;
  final String? atual;

  @override
  State<_CategoriaConversaTela> createState() => _CategoriaConversaTelaState();
}

class _CategoriaConversaTelaState extends State<_CategoriaConversaTela> {
  late String? _selecionada = widget.atual;
  String? _nomeSelecionado;
  bool _ocupada = false;
  String? _erro;

  Future<void> _salvar() async {
    final id = _selecionada;
    if (_ocupada || id == widget.atual) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar categoria da conversa',
      item: _nomeSelecionado ?? 'Sem categoria',
      efeito: 'A alteração será aplicada à classificação desta conversa.',
      confirmar: 'Aplicar categoria',
      icone: Icons.category_outlined,
    );
    if (!confirmou || !mounted || _ocupada) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      final rota = '${widget.rota}/categoria';
      if (id == null) {
        await widget.api.excluir(rota);
      } else {
        await widget.api.gravar('PUT', rota, {'categoriaId': id});
      }
      if (mounted) Navigator.of(context).pop(id ?? '');
    } catch (erro) {
      if (mounted) {
        setState(() {
          _ocupada = false;
          _erro = erroVisivel(erro);
        });
      }
    }
  }

  void _selecionar(String? id, [String? nome]) => setState(() {
    _selecionada = id;
    _nomeSelecionado = nome;
    _erro = null;
  });

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupada,
    child: Scaffold(
      appBar: AppBar(title: const Text('Categoria da conversa')),
      body: ListaPaginada(
        api: widget.api,
        rota: widget.rotaCategorias,
        vazia: 'Nenhuma categoria ativa disponível.',
        cabecalho: [
          Card(
            child: ListTile(
              selected: _selecionada == null,
              leading: const Icon(Icons.label_off_outlined),
              title: const Text('Sem categoria'),
              onTap: _ocupada ? null : () => _selecionar(null),
            ),
          ),
          const SizedBox(height: 10),
        ],
        montar: (categorias) => Column(
          children: [
            for (final item in categorias)
              Card(
                child: ListTile(
                  selected: _selecionada == item['categoriaId'],
                  leading: const Icon(Icons.label_outline_rounded),
                  title: Text(item['nome'] as String),
                  trailing: _selecionada == item['categoriaId']
                      ? const Icon(Icons.check_rounded)
                      : null,
                  onTap: _ocupada
                      ? null
                      : () => _selecionar(
                          item['categoriaId'] as String,
                          item['nome'] as String,
                        ),
                ),
              ),
          ],
        ),
      ),
      bottomNavigationBar: SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              if (_erro case final String erro) ...[
                Aviso(erro, erro: true),
                const SizedBox(height: 8),
              ],
              AcaoPrincipal(
                'Salvar categoria',
                ocupado: _ocupada,
                acao: _selecionada == widget.atual ? null : _salvar,
              ),
            ],
          ),
        ),
      ),
    ),
  );
}
