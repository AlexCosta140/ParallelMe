part of 'conversa_sala.dart';

enum _FormatoBiblioteca {
  todos('Todos', null),
  imagens('Imagens', 'imagem'),
  pdf('PDFs', 'pdf');

  const _FormatoBiblioteca(this.rotulo, this.codigo);
  final String rotulo;
  final String? codigo;
}

class _BibliotecaAnexosConversa extends StatefulWidget {
  const _BibliotecaAnexosConversa({
    required this.api,
    required this.rota,
    required this.titulo,
    required this.abrirMensagem,
  });

  final ParallelMeApi api;
  final String rota;
  final String titulo;
  final ValueChanged<Dados> abrirMensagem;

  @override
  State<_BibliotecaAnexosConversa> createState() =>
      _BibliotecaAnexosConversaState();
}

class _BibliotecaAnexosConversaState extends State<_BibliotecaAnexosConversa> {
  _FormatoBiblioteca _formato = _FormatoBiblioteca.todos;
  int _versao = 0;
  String? _nome;

  Future<void> _buscar() async {
    final termo = await Navigator.of(context).push<String>(
      MaterialPageRoute(builder: (_) => _BuscarAnexoConversa(nome: _nome)),
    );
    if (!mounted || termo == null) return;
    setState(() => _nome = termo.isEmpty ? null : termo);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Anexos da conversa'),
      actions: [
        IconButton(
          onPressed: _buscar,
          icon: const Icon(Icons.search_rounded),
          tooltip: 'Buscar anexo por nome',
        ),
        IconButton(
          onPressed: () => setState(() => _versao++),
          icon: const Icon(Icons.refresh_rounded),
          tooltip: 'Atualizar anexos',
        ),
      ],
    ),
    body: ListaPaginada(
      api: widget.api,
      rota: Uri(
        path: '${widget.rota}/anexos',
        queryParameters: {
          if (_formato.codigo case final String codigo) 'formato': codigo,
          if (_nome case final String nome) 'nome': nome,
        },
      ).toString(),
      versao: _versao,
      vazia: 'Nenhum anexo encontrado neste filtro.',
      cabecalho: [
        if (_nome case final String nome)
          Align(
            alignment: Alignment.centerLeft,
            child: InputChip(
              label: Text(nome, maxLines: 1, overflow: TextOverflow.ellipsis),
              deleteButtonTooltipMessage: 'Limpar busca',
              onDeleted: () => setState(() => _nome = null),
            ),
          ),
        Text(widget.titulo, style: Theme.of(context).textTheme.titleLarge),
        const SizedBox(height: 12),
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            for (final formato in _FormatoBiblioteca.values)
              ChoiceChip(
                label: Text(formato.rotulo),
                selected: _formato == formato,
                onSelected: (selecionado) {
                  if (selecionado) setState(() => _formato = formato);
                },
              ),
          ],
        ),
      ],
      montar: (itens) => Column(
        children: [
          for (final anexo in itens)
            Card(
              child: ListTile(
                leading: Icon(_iconeAnexo(anexo), color: ciano),
                title: Text(anexo['nome'] as String),
                subtitle: Text(
                  'Mensagem ${anexo['numeroSequencial']} · '
                  '${formatarBytes(anexo['tamanhoBytes'] as num)}',
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => Navigator.of(context).push<void>(
                  MaterialPageRoute(
                    builder: (_) => _DetalheAnexoConversa(
                      api: widget.api,
                      rota: '${widget.rota}/mensagens/'
                          '${Uri.encodeComponent(anexo['mensagemId'] as String)}/anexo',
                      anexo: anexo,
                      abrirMensagem: () => widget.abrirMensagem(anexo),
                    ),
                  ),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}

IconData _iconeAnexo(Dados anexo) => anexo['tipoMime'] == 'application/pdf'
    ? Icons.picture_as_pdf_outlined
    : Icons.image_outlined;

class _DetalheAnexoConversa extends StatelessWidget {
  const _DetalheAnexoConversa({
    required this.api,
    required this.rota,
    required this.anexo,
    required this.abrirMensagem,
  });

  final ParallelMeApi api;
  final String rota;
  final Dados anexo;
  final VoidCallback abrirMensagem;

  @override
  Widget build(BuildContext context) {
    final nome = anexo['nome'] as String;
    final pdf = anexo['tipoMime'] == 'application/pdf';
    return Scaffold(
      appBar: AppBar(title: const Text('Detalhe do anexo')),
      body: ColunaCentral(
        largura: 720,
        children: [
          PainelCosmos(
            child: ListTile(
              contentPadding: EdgeInsets.zero,
              leading: Icon(_iconeAnexo(anexo), color: ciano),
              title: Text(nome),
              subtitle: Text(
                '${formatarBytes(anexo['tamanhoBytes'] as num)} · '
                '${horarioFormatado(context, anexo['dataCriacao'] as String)}',
              ),
            ),
          ),
          const SizedBox(height: 12),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              if (!pdf || reproducaoNativaDisponivel)
                OutlinedButton.icon(
                  onPressed: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => _PreviaAnexoConversa(api: api, rota: rota, nome: nome),
                    ),
                  ),
                  icon: const Icon(Icons.visibility_outlined),
                  label: const Text('Visualizar'),
                ),
              if (pdf)
                OutlinedButton.icon(
                  onPressed: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => _TextoPdfConversa(api: api, rota: '$rota/texto'),
                    ),
                  ),
                  icon: const Icon(Icons.text_snippet_outlined),
                  label: const Text('Ler texto do PDF'),
                ),
              OutlinedButton.icon(
                onPressed: abrirMensagem,
                icon: const Icon(Icons.chat_bubble_outline_rounded),
                label: const Text('Abrir mensagem'),
              ),
              FilledButton.icon(
                onPressed: () => _salvarAnexoConversa(context, api, rota, nome),
                icon: const Icon(Icons.download_outlined),
                label: const Text('Baixar arquivo'),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

class _RevisarAnexoConversa extends StatelessWidget {
  const _RevisarAnexoConversa({required this.nome, required this.mensagem});

  final String nome;
  final String mensagem;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Revisar envio do anexo')),
    body: ColunaCentral(
      largura: 720,
      children: [
        PainelCosmos(
          child: ListTile(
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.attach_file_rounded, color: ciano),
            title: Text(nome),
            subtitle: const Text('O arquivo fica disponível no seu histórico e usa a cota da sua conta.'),
          ),
        ),
        const SizedBox(height: 12),
        SelectableText(mensagem),
        const SizedBox(height: 16),
        FilledButton.icon(
          onPressed: () => Navigator.of(context).pop(true),
          icon: const Icon(Icons.send_rounded),
          label: const Text('Enviar mensagem e anexo'),
        ),
      ],
    ),
  );
}

Future<void> _salvarAnexoConversa(
  BuildContext context,
  ParallelMeApi api,
  String rota,
  String nome,
) async {
  try {
    final bytes = await api.baixarArquivoAutenticado(rota);
    if (!context.mounted) return;
    final extensao = nome.split('.').last;
    if (kIsWeb) {
      await FileSaver.instance.saveFile(name: 'anexo', bytes: bytes, fileExtension: extensao);
    } else {
      await FileSaver.instance.saveAs(
        name: 'anexo',
        bytes: bytes,
        fileExtension: extensao,
        mimeType: MimeType.custom,
        customMimeType: 'application/octet-stream',
      );
    }
  } catch (erro) {
    if (context.mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(erroVisivel(erro))),
      );
    }
  }
}


class _BuscarAnexoConversa extends StatefulWidget {
  const _BuscarAnexoConversa({required this.nome});

  final String? nome;

  @override
  State<_BuscarAnexoConversa> createState() => _BuscarAnexoConversaState();
}

class _BuscarAnexoConversaState extends State<_BuscarAnexoConversa> {
  late final _nome = TextEditingController(text: widget.nome);

  @override
  void dispose() {
    _nome.dispose();
    super.dispose();
  }

  void _buscar() => Navigator.of(context).pop(_nome.text.trim());

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Buscar anexos')),
    body: ColunaCentral(
      largura: 600,
      children: [
        TextField(
          controller: _nome,
          maxLength: 120,
          textInputAction: TextInputAction.search,
          onSubmitted: (_) => _buscar(),
          decoration: const InputDecoration(
            labelText: 'Nome do arquivo',
            prefixIcon: Icon(Icons.search_rounded),
          ),
        ),
        FilledButton(onPressed: _buscar, child: const Text('Buscar')),
      ],
    ),
  );
}
