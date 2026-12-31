part of 'administracao.dart';

const _consultasDisponiveis = {
  ..._consultasOperacionais,
  ..._consultasGestao,
  ..._consultasPrivacidade,
  ..._consultasAtendimento,
  ..._consultasCatalogos,
  ..._consultasIa,
  ..._consultasComerciaisAdmin,
};

enum _FormatoConsulta { lista, paginada, detalhe, parametros }

class _ConsultaOperacional {
  const _ConsultaOperacional(
    this.titulo,
    this.caminho,
    this.formato,
    this.campos, {
    this.campoTitulo,
    this.identificador,
    this.campoPai = 'backupId',
    this.destinos = const [],
    this.periodo = false,
    this.categoria = false,
    this.dias = false,
    this.filtro,
    this.opcoes = const {},
    this.permissaoExtra,
    this.projetar,
    this.dadosAusentes,
  });

  final String titulo;
  final String caminho;
  final _FormatoConsulta formato;
  final Map<String, String> campos;
  final String? campoTitulo;
  final String? identificador;
  final String campoPai;
  final List<String> destinos;
  final bool periodo;
  final bool categoria;
  final bool dias;
  final String? filtro;
  final Map<String, String> opcoes;
  final String? permissaoExtra;
  final Dados Function(Dados)? projetar;
  final Dados? dadosAusentes;
}

List<Widget> _atalhosOperacionais(
  BuildContext context,
  ParallelMeApi api,
  Set<String> codigos,
) => [
  for (final grupo in {
    ..._gruposOperacionais,
    ..._gruposGestao,
    ..._gruposComerciais,
  }.entries)
    if (codigos.contains(grupo.key.$2))
      Card(
        child: ExpansionTile(
          leading: const Icon(Icons.dashboard_outlined, color: ciano),
          title: Text(grupo.key.$1),
          children: [
            for (final chave in grupo.value)
              if (_permitida(_consultasDisponiveis[chave]!, codigos))
                ListTile(
                  title: Text(_consultasDisponiveis[chave]!.titulo),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => _abrir(
                    context,
                    _ConsultaOperacionalTela(
                      api: api,
                      chave: chave,
                      codigos: codigos,
                    ),
                  ),
                ),
          ],
        ),
      ),
];

bool _permitida(_ConsultaOperacional consulta, Set<String> codigos) =>
    consulta.permissaoExtra == null ||
    codigos.contains(consulta.permissaoExtra);

class _ConsultaOperacionalTela extends StatefulWidget {
  const _ConsultaOperacionalTela({
    required this.api,
    required this.chave,
    required this.codigos,
    this.id,
    this.pai,
    this.estadoPai,
  });
  final ParallelMeApi api;
  final String chave;
  final Set<String> codigos;
  final String? id;
  final String? pai;
  final String? estadoPai;

  @override
  State<_ConsultaOperacionalTela> createState() => _ConsultaOperacionalState();
}

class _ConsultaOperacionalState extends State<_ConsultaOperacionalTela> {
  _ConsultaOperacional get _consulta => _consultasDisponiveis[widget.chave]!;
  DateTimeRange? _periodo;
  int? _categoria;
  int _dias = 30;
  int _versao = 0;
  String? _filtro;
  late Future<Object?> _dados = _carregar();
  late final Future<Dados> _contaAtendente = widget.api.obterConta();


  Future<Object?> _carregar() async {
    try {
      return await widget.api.consultar(_rota);
    } on ApiFalha catch (erro) {
      if (erro.status == 404 && _consulta.dadosAusentes != null) {
        return _consulta.dadosAusentes;
      }
      rethrow;
    }
  }

  String get _rota {
    final consulta = _consulta;
    return Uri(
      pathSegments: [
        for (final segmento in consulta.caminho.split('/'))
          switch (segmento) {
            '{id}' => widget.id!,
            '{pai}' => widget.pai!,
            _ => segmento,
          },
      ],
      queryParameters: {
        ..._parametrosPeriodo(_periodo),
        if (_categoria != null) 'categoria': '$_categoria',
        if (consulta.dias) 'dias': '$_dias',
        if (_filtro != null && consulta.filtro != null)
          consulta.filtro!: _filtro!,
      },
    ).toString();
  }

  void _atualizar([VoidCallback? mudar]) => setState(() {
    mudar?.call();
    _versao++;
    if (_consulta.formato != _FormatoConsulta.paginada) {
      _dados = _carregar();
    }
  });

  Future<void> _escolher() async {
    final hoje = DateTime.now().toUtc();
    final periodo = await showDateRangePicker(
      context: context,
      firstDate: DateTime(1),
      lastDate: DateTime(hoje.year, hoje.month, hoje.day),
      initialDateRange: _periodo,
    );
    if (!mounted || periodo == null) return;
    final inicio = DateTime.utc(
      periodo.start.year,
      periodo.start.month,
      periodo.start.day,
    );
    final fim = DateTime.utc(
      periodo.end.year,
      periodo.end.month,
      periodo.end.day,
    );
    if (fim.difference(inicio).inDays >= 90) {
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(const SnackBar(content: Text('Selecione até 90 dias.')));
      return;
    }
    _atualizar(() => _periodo = periodo);
  }

  @override
  Widget build(BuildContext context) {
    final consulta = _consulta;
    final filtros = <Widget>[
      if (consulta.periodo)
        _FiltroPeriodo(
          periodo: _periodo,
          escolher: _escolher,
          limpar: () => _atualizar(() => _periodo = null),
        ),
      if (consulta.categoria)
        TextField(
          keyboardType: TextInputType.number,
          textInputAction: TextInputAction.search,
          decoration: const InputDecoration(
            labelText: 'Código da categoria',
            helperText:
                'Pressione Enter para aplicar. Deixe em branco para consultar todas.',
          ),
          onSubmitted: (valor) {
            final texto = valor.trim();
            final categoria = int.tryParse(texto);
            if (texto.isNotEmpty &&
                (categoria == null || categoria < 1 || categoria > 32767)) {
              ScaffoldMessenger.of(context).showSnackBar(
                const SnackBar(
                  content: Text(
                    'Informe um código de categoria entre 1 e 32767.',
                  ),
                ),
              );
              return;
            }
            _atualizar(() => _categoria = categoria);
          },
        ),
      if (consulta.dias)
        DropdownButtonFormField<int>(
          initialValue: _dias,
          decoration: const InputDecoration(labelText: 'Período'),
          items: [
            for (final dias in [7, 30, 90, 365])
              DropdownMenuItem(value: dias, child: Text('Últimos $dias dias')),
          ],
          onChanged: (valor) {
            if (valor != null) _atualizar(() => _dias = valor);
          },
        ),
      if (consulta.filtro != null)
        DropdownButtonFormField<String>(
          initialValue: _filtro ?? '',
          decoration: const InputDecoration(labelText: 'Situação'),
          items: [
            const DropdownMenuItem(value: '', child: Text('Todas')),
            for (final opcao in consulta.opcoes.entries)
              DropdownMenuItem(value: opcao.key, child: Text(opcao.value)),
          ],
          onChanged: (valor) =>
              _atualizar(() => _filtro = valor == '' ? null : valor),
        ),
      ..._botoesGestao(
        context,
        widget.api,
        widget.codigos,
        'lista-${widget.chave}',
        () => _atualizar(),
        id: widget.id,
      ),
      const SizedBox(height: 12),
    ];
    return Scaffold(
      appBar: AppBar(
        title: Text(consulta.titulo),
        actions: [
          IconButton(
            onPressed: () => _atualizar(),
            tooltip: 'Atualizar consulta',
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      body: consulta.formato == _FormatoConsulta.paginada
          ? ListaPaginada(
              api: widget.api,
              rota: _rota,
              versao: _versao,
              vazia: 'Nenhum registro encontrado.',
              cabecalho: filtros,
              montar: (itens) => Column(children: _cartoes(itens)),
            )
          : ColunaCentral(
              largura: 900,
              children: [
                ...filtros,
                FutureBuilder<Object?>(
                  future: _dados,
                  builder: (context, estado) {
                    if (estado.connectionState != ConnectionState.done)
                      return const LinearProgressIndicator();
                    if (estado.hasError)
                      return Column(
                        children: [
                          Aviso(erroVisivel(estado.error), erro: true),
                          TextButton(
                            onPressed: () => _atualizar(),
                            child: const Text('Tentar novamente'),
                          ),
                        ],
                      );
                    final itens = switch (consulta.formato) {
                      _FormatoConsulta.detalhe => [objeto(estado.data)],
                      _FormatoConsulta.parametros => lista(
                        objeto(estado.data)['parametros'],
                      ),
                      _ => lista(estado.data),
                    };
                    return Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        if (itens.isEmpty)
                          const Aviso('Nenhum registro encontrado.'),
                        ..._cartoes(itens),
                      ],
                    );
                  },
                ),
              ],
            ),
    );
  }

  List<Widget> _cartoes(List<Dados> itens) => [
    if (itens.isNotEmpty && _analisesOperacionais.containsKey(widget.chave))
      Padding(
        padding: const EdgeInsets.only(bottom: 12),
        child: Align(
          alignment: Alignment.centerLeft,
          child: OutlinedButton.icon(
            icon: const Icon(Icons.bar_chart_rounded),
            label: const Text('Abrir análise visual'),
            onPressed: () => _abrir(
              context,
              _AnaliseOperacionalTela(
                consulta: _consulta,
                contexto: _analisesOperacionais[widget.chave]!,
                itens: itens,
                periodo: _periodo,
                categoria: _categoria,
              ),
            ),
          ),
        ),
      ),
    for (final item in itens.map(
      (dado) => {
        ...(_consulta.projetar?.call(dado) ?? dado),
        if (widget.estadoPai != null) 'estadoPedido': widget.estadoPai,
      },
    ))
      Padding(
        padding: const EdgeInsets.only(bottom: 8),
        child: PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (_consulta.campoTitulo case final String chave)
                if (item[chave] != null)
                  Text(
                    _valor(chave, item[chave]),
                    style: Theme.of(context).textTheme.titleMedium,
                  ),
              for (final campo in _consulta.campos.entries)
                if (item[campo.key] != null &&
                    !(_detalhesOperacionais[widget.chave]?.camposLongos
                          .containsKey(campo.key) ?? false))
                  Padding(
                    padding: const EdgeInsets.only(top: 4),
                    child: SelectableText(
                      '${campo.value} · ${_valor(campo.key, item[campo.key])}',
                    ),
                  ),
              if (_detalhesOperacionais[widget.chave] case final _DetalheOperacional detalhe)
                TextButton.icon(
                  icon: const Icon(Icons.chevron_right_rounded),
                  label: const Text('Abrir detalhes do registro'),
                  onPressed: () => _abrir(
                    context,
                    _RegistroOperacionalTela(consulta: _consulta, detalhe: detalhe, item: item),
                  ),
                ),
              ..._botoesGestao(
                context,
                widget.api,
                widget.codigos,
                widget.chave,
                () => _atualizar(),
                item: item,
                id: item[_consulta.identificador]?.toString() ?? widget.id,
              ),
              ..._botaoRestaurarParametro(
                context,
                widget.api,
                widget.codigos,
                widget.chave,
                widget.id,
                item,
                () => _atualizar(),
              ),
              if (widget.chave == 'chamado-gestao' &&
                  widget.codigos.contains(_atenderChamados))
                if (widget.id case final String id)
                TextButton.icon(
                  icon: const Icon(Icons.attach_file_rounded),
                  onPressed: () => _abrir(
                    context,
                    AnexosChamadoTela(
                      api: widget.api,
                      rotaChamado: '$_chamadosOperacao/${Uri.encodeComponent(id)}',
                      atendimento: true,
                      status: item['status'] as String?,
                    ),
                  ),
                  label: const Text('Anexos do atendimento'),
                ),
              if (widget.chave == 'chamado-mensagens' &&
                  widget.codigos.contains(_atenderChamados) &&
                  widget.estadoPai != 'ENCERRADO' &&
                  item['tipoAutor'] == 'SUPORTE')
                if ((widget.id, item['mensagemChamadoId']) case (final String chamado, final String mensagem))
                  FutureBuilder<Dados>(
                    future: _contaAtendente,
                    builder: (context, conta) {
                      if (conta.data?['perfil'] is! Dados ||
                          objeto(conta.data?['perfil'])['usuarioId'] != item['autorUsuarioId']) {
                        return const SizedBox.shrink();
                      }
                      final interna = item['notaInterna'] == true;
                      return TextButton.icon(
                        onPressed: () => _abrir(
                          context,
                          EnviarAnexoChamadoTela(
                            api: widget.api,
                            rota: '$_chamadosOperacao/${Uri.encodeComponent(chamado)}/anexos',
                            atendimento: true,
                            mensagemId: mensagem,
                            notaInterna: interna,
                          ),
                        ),
                        icon: const Icon(Icons.attach_file_rounded),
                        label: Text(interna ? 'Anexar à nota interna' : 'Anexar à resposta'),
                      );
                    },
                  ),
              for (final destino in _consulta.destinos)
                if (_permitida(_consultasDisponiveis[destino]!, widget.codigos))
                  if (item[_consulta.identificador]?.toString() ?? widget.id
                      case final String id)
                    TextButton.icon(
                      icon: const Icon(Icons.chevron_right_rounded),
                      onPressed: () => _abrir(
                        context,
                        _ConsultaOperacionalTela(
                          api: widget.api,
                          chave: destino,
                          id: id,
                          pai: item[_consulta.campoPai] as String?,
                          estadoPai: item['status'] is String
                              ? item['status'] as String
                              : null,
                          codigos: widget.codigos,
                        ),
                      ),
                      label: Text(_consultasDisponiveis[destino]!.titulo),
                    ),
            ],
          ),
        ),
      ),
  ];

  String _valor(String chave, Object? valor) =>
      _valorOperacional(context, chave, valor);
}

String _valorOperacional(BuildContext context, String chave, Object? valor) => switch (valor) {
    bool ativo => ativo ? 'Sim' : 'Não',
    int numero => MaterialLocalizations.of(context).formatDecimal(numero),
    double numero => numero.toStringAsFixed(2).replaceAll('.', ','),
    List valores when valores.every((item) => item is String) =>
      valores.isEmpty ? 'Nenhuma' : valores.join(' · '),
    String texto when RegExp(r'^\d{4}-\d{2}-\d{2}T').hasMatch(texto) =>
      horarioFormatado(context, texto),
    String texto when chave == 'dia' && DateTime.tryParse(texto) != null =>
      MaterialLocalizations.of(
        context,
      ).formatCompactDate(DateTime.parse(texto)),
    String texto => texto,
    _ => '$valor',
  };
