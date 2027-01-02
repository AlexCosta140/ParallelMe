part of 'ajuda.dart';

class _PerguntaAjudaTela extends StatefulWidget {
  const _PerguntaAjudaTela({required this.api});

  final ParallelMeApi api;

  @override
  State<_PerguntaAjudaTela> createState() => _PerguntaAjudaTelaState();
}

class _PerguntaAjudaTelaState extends State<_PerguntaAjudaTela> {
  final _form = GlobalKey<FormState>();
  final _pergunta = TextEditingController();

  @override
  void dispose() {
    _pergunta.dispose();
    super.dispose();
  }

  void _avancar({bool escolherArtigos = false}) {
    if (!_form.currentState!.validate()) return;
    FocusScope.of(context).unfocus();
    final pergunta = _pergunta.text.trim();
    _abrir<void>(
      context,
      escolherArtigos
          ? _FontesAjudaTela(api: widget.api, pergunta: pergunta)
          : _RespostaAjudaTela(api: widget.api, pergunta: pergunta),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Assistente de ajuda')),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 720,
        children: [
          const Aviso(
            'Faça uma pergunta para encontrar orientações nos artigos do ParallelMe.',
          ),
          const SizedBox(height: 12),
          TextFormField(
            controller: _pergunta,
            minLines: 3,
            maxLines: 6,
            maxLength: 700,
            decoration: const InputDecoration(labelText: 'Qual é sua dúvida?'),
            validator: (valor) {
              final tamanho = valor?.trim().length ?? 0;
              if (tamanho < 3 || tamanho > 700) {
                return 'Informe uma pergunta de 3 a 700 caracteres.';
              }
              return null;
            },
          ),
          FilledButton(
            onPressed: _avancar,
            child: const Text('Buscar resposta'),
          ),
          TextButton(
            onPressed: () => _avancar(escolherArtigos: true),
            child: const Text('Escolher os artigos da consulta'),
          ),
        ],
      ),
    ),
  );
}

class _FontesAjudaTela extends StatefulWidget {
  const _FontesAjudaTela({required this.api, required this.pergunta});

  final ParallelMeApi api;
  final String pergunta;

  @override
  State<_FontesAjudaTela> createState() => _FontesAjudaTelaState();
}

class _FontesAjudaTelaState extends State<_FontesAjudaTela> {
  final _artigos = <String, String>{};
  final _busca = TextEditingController();
  String _termo = '';
  String? _erroBusca;

  @override
  void dispose() {
    _busca.dispose();
    super.dispose();
  }

  void _buscar() {
    final termo = _busca.text.trim();
    if (termo.isNotEmpty && termo.length < 3) {
      setState(() => _erroBusca = 'Informe pelo menos três caracteres.');
      return;
    }
    FocusScope.of(context).unfocus();
    setState(() {
      _termo = termo;
      _erroBusca = null;
    });
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Escolher artigos de ajuda')),
    body: ListaPaginada(
      api: widget.api,
      rota: _termo.isEmpty
          ? '$_suporte/artigos'
          : Uri(
              path: '$_suporte/pesquisa-artigos',
              queryParameters: {'termo': _termo},
            ).toString(),
      vazia: 'Nenhum artigo publicado encontrado.',
      cabecalho: [
        TextField(
          controller: _busca,
          maxLength: 120,
          textInputAction: TextInputAction.search,
          onSubmitted: (_) => _buscar(),
          decoration: InputDecoration(
            labelText: 'Buscar pelo assunto',
            errorText: _erroBusca,
            suffixIcon: IconButton(
              tooltip: 'Buscar artigos',
              icon: const Icon(Icons.search_rounded),
              onPressed: _buscar,
            ),
          ),
        ),
        Text('${_artigos.length} de 3 artigos selecionados'),
        Wrap(
          spacing: 8,
          children: [
            for (final artigo in _artigos.entries)
              InputChip(
                label: Text(
                  artigo.value,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                ),
                onDeleted: () => setState(() => _artigos.remove(artigo.key)),
              ),
          ],
        ),
        FilledButton(
          onPressed: _artigos.isEmpty
              ? null
              : () => _abrir<void>(
                  context,
                  _RespostaAjudaTela(
                    api: widget.api,
                    pergunta: widget.pergunta,
                    artigos: _artigos.keys.toList(),
                  ),
                ),
          child: const Text('Consultar artigos'),
        ),
      ],
      montar: (itens) => Column(
        children: [for (final item in itens) Card(child: _selecaoArtigo(item))],
      ),
    ),
  );

  Widget _selecaoArtigo(Dados item) {
    final slug = item['slug'] as String;
    final titulo = item['titulo'] as String;
    final selecionado = _artigos.containsKey(slug);
    return CheckboxListTile(
      value: selecionado,
      title: Text(titulo),
      subtitle: Text(item['resumo'] as String? ?? ''),
      onChanged: !selecionado && _artigos.length >= 3
          ? null
          : (valor) => setState(() {
              if (valor == true) {
                _artigos[slug] = titulo;
              } else {
                _artigos.remove(slug);
              }
            }),
    );
  }
}

class _RespostaAjudaTela extends StatefulWidget {
  const _RespostaAjudaTela({
    required this.api,
    required this.pergunta,
    this.artigos = const [],
  });

  final ParallelMeApi api;
  final String pergunta;
  final List<String> artigos;

  @override
  State<_RespostaAjudaTela> createState() => _RespostaAjudaTelaState();
}

class _RespostaAjudaTelaState extends State<_RespostaAjudaTela> {
  late Future<Dados> _dados = _consultar();
  bool _incluirPergunta = false;

  Future<Dados> _consultar() async => objeto(
    await widget.api.gravar('POST', '$_suporte/assistente/respostas-locais', {
      'pergunta': widget.pergunta,
      if (widget.artigos.isNotEmpty) 'artigos': widget.artigos,
    }),
  );

  Future<void> _chamado() async {
    final id = await _abrir<String>(
      context,
      _FormularioChamado(
        api: widget.api,
        perguntaAjuda: _incluirPergunta ? widget.pergunta : null,
      ),
    );
    if (id != null && mounted) {
      await _abrir<void>(context, _ChamadoTela(api: widget.api, id: id));
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Resultado da consulta'),
      actions: [
        IconButton(
          onPressed: _chamado,
          icon: const Icon(Icons.support_agent_outlined),
          tooltip: 'Abrir chamado',
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _consultar()),
      montar: (dados) {
        final fontes = dados['fontes'] is List
            ? lista(dados['fontes'])
            : [if (dados['encontrada'] == true) dados];
        return ColunaCentral(
          largura: 720,
          children: [
            Text(
              widget.pergunta,
              style: Theme.of(context).textTheme.titleLarge,
            ),
            const SizedBox(height: 12),
            if (fontes.isEmpty)
              const Aviso(
                'Nenhum trecho dos artigos publicados respondeu à sua pergunta.',
              ),
            for (final fonte in fontes)
              Padding(
                padding: const EdgeInsets.only(bottom: 12),
                child: PainelCosmos(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      SelectableText(fonte['trecho'] as String),
                      ListTile(
                        contentPadding: EdgeInsets.zero,
                        title: Text(fonte['titulo'] as String),
                        subtitle: const Text('Abrir artigo de origem'),
                        trailing: const Icon(Icons.chevron_right_rounded),
                        onTap: () => _abrir<void>(
                          context,
                          _ArtigoTela(
                            api: widget.api,
                            slug: fonte['slug'] as String,
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            const SizedBox(height: 12),
            CheckboxListTile(
              contentPadding: EdgeInsets.zero,
              title: const Text(
                'Levar minha pergunta para o formulário do chamado',
              ),
              value: _incluirPergunta,
              onChanged: (valor) =>
                  setState(() => _incluirPergunta = valor == true),
            ),
            OutlinedButton.icon(
              onPressed: _chamado,
              icon: const Icon(Icons.support_agent_outlined),
              label: const Text('Abrir chamado'),
            ),
          ],
        );
      },
    ),
  );
}
