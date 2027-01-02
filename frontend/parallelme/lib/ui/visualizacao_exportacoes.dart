part of 'exportacoes_dados.dart';

const _categoriasExportacao = {
  'Identidade e preferências': (
    Icons.badge_outlined,
    [
      'perfil',
      'preferencias-conta',
      'onboarding',
      'sessoes',
      'identidades-externas',
    ],
  ),
  'Privacidade e suporte': (
    Icons.privacy_tip_outlined,
    [
      'aceites-e-consentimentos',
      'solicitacoes',
      'suporte',
      'notificacoes',
      'preferencias-notificacoes',
    ],
  ),
  'Assinatura e recursos': (
    Icons.receipt_long_outlined,
    ['assinatura', 'pagamentos', 'creditos', 'armazenamento', 'arquivos'],
  ),
  'Histórias e memórias': (
    Icons.auto_stories_outlined,
    [
      'historias',
      'memorias',
      'historico-historias',
      'historico-memorias',
      'colecoes',
      'itens-colecoes',
    ],
  ),
  'Conversas e avatares': (
    Icons.forum_outlined,
    ['conversas', 'chats', 'comentarios', 'avatares'],
  ),
  'Agenda pessoal': (
    Icons.calendar_month_outlined,
    ['agenda-pessoal', 'avisos-vistos-agenda'],
  ),
  'Decisões e missões': (
    Icons.flag_outlined,
    [
      'missoes',
      'etapas-missoes',
      'bifurcacoes',
      'alternativas',
      'historico-bifurcacoes',
      'historico-alternativas',
      'marcos',
    ],
  ),
};

class _ExplorarExportacao extends StatelessWidget {
  const _ExplorarExportacao({required this.api, required this.id});

  final ParallelMeApi api;
  final String id;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Meus dados pessoais')),
    body: ColunaCentral(
      largura: 760,
      children: [
        const Aviso(
          'Consulte os dados disponíveis nesta autorização. Cada seção pode ser baixada em JSON na tela anterior.',
        ),
        const SizedBox(height: 12),
        for (final categoria in _categoriasExportacao.entries)
          Card(
            child: ListTile(
              leading: Icon(categoria.value.$1, color: ciano),
              title: Text(categoria.key),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => _CategoriaExportacao(
                    api: api,
                    id: id,
                    titulo: categoria.key,
                    secoes: categoria.value.$2,
                  ),
                ),
              ),
            ),
          ),
      ],
    ),
  );
}

class _CategoriaExportacao extends StatelessWidget {
  const _CategoriaExportacao({
    required this.api,
    required this.id,
    required this.titulo,
    required this.secoes,
  });

  final ParallelMeApi api;
  final String id;
  final String titulo;
  final List<String> secoes;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(titulo)),
    body: ColunaCentral(
      largura: 760,
      children: [
        for (final secao in secoes)
          Card(
            child: ListTile(
              leading: const Icon(Icons.description_outlined, color: ciano),
              title: Text(_secoes[secao]!),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) =>
                      _SecaoExportacao(api: api, id: id, secao: secao),
                ),
              ),
            ),
          ),
      ],
    ),
  );
}

class _SecaoExportacao extends StatefulWidget {
  const _SecaoExportacao({
    required this.api,
    required this.id,
    required this.secao,
  });

  final ParallelMeApi api;
  final String id;
  final String secao;

  @override
  State<_SecaoExportacao> createState() => _SecaoExportacaoState();
}

class _SecaoExportacaoState extends State<_SecaoExportacao> {
  int _pagina = 1;
  late Future<Dados> _dados = _carregar();
  final _selecionados = <int, Dados>{};
  bool _comparando = false;

  Future<Dados> _carregar() async {
    final pagina = _pagina;
    try {
      final bytes = await widget.api.baixarExportacao(
        widget.id,
        widget.secao,
        pagina,
      );
      final envelope = objeto(jsonDecode(utf8.decode(bytes)));
      if (envelope['secao'] != widget.secao ||
          envelope['pagina'] != pagina ||
          !envelope.containsKey('dados')) {
        throw const ApiFalha(
          'O conteúdo recebido não corresponde à seção consultada.',
        );
      }
      return envelope;
    } on FormatException {
      throw const ApiFalha(
        'O conteúdo desta seção não está em um formato válido.',
      );
    } on ApiFalha catch (erro) {
      if (erro.status == 404) {
        throw const ApiFalha(
          'A seção não está acessível nesta autorização. Confira a validade e a sessão da exportação.',
        );
      }
      rethrow;
    }
  }

  void _ir(int pagina) => setState(() {
    _pagina = pagina;
    _selecionados.clear();
    _dados = _carregar();
  });

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(_secoes[widget.secao]!),
      actions: [
        if (_revisoesExportadas.containsKey(widget.secao))
          IconButton(
            tooltip: _comparando
                ? 'Cancelar comparação'
                : 'Selecionar versões para comparar',
            icon: Icon(
              _comparando ? Icons.close_rounded : Icons.compare_arrows_rounded,
            ),
            onPressed: () => setState(() {
              _comparando = !_comparando;
              _selecionados.clear();
            }),
          ),
      ],
    ),
    bottomNavigationBar: _comparando ? _barraComparacao(context) : null,
    body: Leitura(
      futuro: _dados,
      recarregar: () => _ir(_pagina),
      montar: (envelope) {
        final valor = envelope['dados'];
        final registros = _registrosDaSecao(
          widget.secao,
          valor,
          _pagina,
        ).toList();
        final paginada = !_paginaUnica.contains(widget.secao);
        final revisao = _revisoesExportadas[widget.secao];
        return SafeArea(
          top: false,
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 880),
              child: ListView.builder(
                padding: const EdgeInsets.all(16),
                itemCount: registros.length + 1,
                itemBuilder: (context, indice) {
                  if (indice == registros.length) {
                    return Column(
                      children: [
                        if (registros.isEmpty)
                          const Aviso('Nenhum dado disponível nesta página.'),
                        if (paginada)
                          Paginacao(
                            pagina: _pagina,
                            temProxima: _pagina < 10000 && _temMais(valor),
                            ir: _ir,
                          ),
                      ],
                    );
                  }
                  final (tipo, registro) = registros[indice];
                  if (tipo != null && registro is Dados) {
                    final data = registro[tipo.chaveData];
                    final texto = registro[tipo.chaveTexto];
                    final versao = registro['versao'];
                    final numero = versao ?? registro['revisaoId'];
                    if (_comparando && revisao != null) {
                      final id = registro[revisao.$1];
                      final existente = _selecionados.containsKey(indice);
                      final primeiro = _selecionados.values.firstOrNull;
                      final elegivel =
                          id is String &&
                          id.isNotEmpty &&
                          (primeiro == null || primeiro[revisao.$1] == id);
                      return Card(
                        child: CheckboxListTile(
                          title: Text(tipo.nome(registro)),
                          subtitle: Text(
                            [
                              if (numero != null)
                                '${versao == null ? 'Revisão' : 'Versão'} $numero',
                              if (data is String) _dataExportada(context, data),
                            ].join(' · '),
                          ),
                          value: existente,
                          onChanged:
                              existente || elegivel && _selecionados.length < 2
                              ? (marcado) => setState(() {
                                  if (marcado == true) {
                                    _selecionados[indice] = registro;
                                  } else {
                                    _selecionados.remove(indice);
                                  }
                                })
                              : null,
                        ),
                      );
                    }
                    return Card(
                      child: ListTile(
                        title: Text(
                          tipo.nome(registro),
                          maxLines: 2,
                          overflow: TextOverflow.ellipsis,
                        ),
                        subtitle: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            if (numero != null)
                              Text(
                                '${versao == null ? 'Revisão' : 'Versão'} $numero',
                              ),
                            if (data is String)
                              Text(_dataExportada(context, data)),
                            if (texto is String && texto.trim().isNotEmpty)
                              Text(
                                texto.trim(),
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                              ),
                          ],
                        ),
                        trailing: const Icon(Icons.chevron_right_rounded),
                        onTap: () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => _RegistroExportado(
                              api: widget.api,
                              id: widget.id,
                              tipo: tipo,
                              registro: registro,
                            ),
                          ),
                        ),
                      ),
                    );
                  }
                  return Padding(
                    padding: const EdgeInsets.only(bottom: 12),
                    child: PainelCosmos(
                      child: _CamposExportados(valor: registro),
                    ),
                  );
                },
              ),
            ),
          ),
        );
      },
    ),
  );

  Widget? _barraComparacao(BuildContext context) {
    final revisao = _revisoesExportadas[widget.secao];
    final tipo = _tiposExportados[widget.secao];
    if (revisao == null || tipo == null) return null;
    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            const Text(
              'Selecione duas revisões do mesmo registro nesta página.',
            ),
            const SizedBox(height: 8),
            FilledButton(
              onPressed: _selecionados.length != 2
                  ? null
                  : () => Navigator.of(context).push<void>(
                      MaterialPageRoute(
                        builder: (_) => _ComparacaoExportada(
                          api: widget.api,
                          id: widget.id,
                          titulo: revisao.$2,
                          tipo: tipo,
                          registros: _selecionados.values.toList(
                            growable: false,
                          ),
                        ),
                      ),
                    ),
              child: Text('Comparar versões (${_selecionados.length}/2)'),
            ),
          ],
        ),
      ),
    );
  }

  bool _temMais(Object? dados) => switch (dados) {
    List itens => itens.isNotEmpty,
    Map campos => campos.values.any(_temMais),
    _ => false,
  };
}

class _CamposExportados extends StatelessWidget {
  const _CamposExportados({required this.valor});

  final Object? valor;

  @override
  Widget build(BuildContext context) => switch (valor) {
    Map mapa => Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (mapa.isEmpty) const Text('Nenhum dado disponível.'),
        for (final campo in mapa.entries)
          Padding(
            padding: const EdgeInsets.only(bottom: 10),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  _rotulo(campo.key.toString()),
                  style: Theme.of(context).textTheme.labelLarge,
                ),
                _CamposExportados(valor: campo.value),
              ],
            ),
          ),
      ],
    ),
    List itens => Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (itens.isEmpty) const Text('Nenhum registro.'),
        for (final item in itens)
          Padding(
            padding: const EdgeInsets.only(left: 8, top: 4, bottom: 4),
            child: _CamposExportados(valor: item),
          ),
      ],
    ),
    bool ativo => Text(ativo ? 'Sim' : 'Não'),
    String texto => SelectableText(texto.isEmpty ? 'Sem valor' : texto),
    null => const Text('Sem valor'),
    _ => SelectableText(valor.toString()),
  };

  String _rotulo(String chave) {
    final frase = chave.replaceAllMapped(
      RegExp(r'([a-z0-9])([A-Z])'),
      (m) => '${m[1]} ${m[2]}',
    );
    if (frase.isEmpty) return 'Campo';
    return frase[0].toUpperCase() + frase.substring(1);
  }
}

String _dataExportada(BuildContext context, String texto) {
  final data = DateTime.tryParse(texto);
  if (data == null) return texto;
  if (RegExp(r'^\d{4}-\d{2}-\d{2}$').hasMatch(texto)) {
    return MaterialLocalizations.of(context).formatCompactDate(data);
  }
  return horarioFormatado(context, texto);
}
