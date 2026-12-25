part of 'comercial.dart';

const _rotaAssinatura = '$_rota/assinatura';

Future<void> _abrirDetalhePlano(
  BuildContext context,
  ParallelMeApi api,
  Dados plano,
) => Navigator.of(context).push<void>(
  MaterialPageRoute(
    builder: (_) => _DetalhePlanoTela(api: api, plano: plano),
  ),
);

bool _planoContratavel(Dados plano) =>
    plano['disponivelParaVenda'] == true && plano['valorMensal'] != null;

Widget _limitesPlano(BuildContext context, Dados plano) => Column(
  crossAxisAlignment: CrossAxisAlignment.start,
  children: [
    _Campo('Mensalidade', valorComercial(context, plano, 'valorMensal')),
    _Campo(
      'Vidas incluídas',
      _quantidadeCreditos(context, plano['quantidadeVidasIncluidas']),
    ),
    _Campo(
      'Franquia de créditos',
      _quantidadeCreditos(context, plano['franquiaCreditos']),
    ),
    _Campo('Armazenamento', switch (plano['cotaArmazenamentoBytes']) {
      final num bytes => formatarBytes(bytes),
      _ => 'Indisponível',
    }),
  ],
);

class _DetalhePlanoTela extends StatelessWidget {
  const _DetalhePlanoTela({required this.api, required this.plano});

  final ParallelMeApi api;
  final Dados plano;

  @override
  Widget build(BuildContext context) {
    final nome = plano['nome'] as String;
    return Scaffold(
      appBar: AppBar(title: const Text('Detalhes do plano')),
      body: ColunaCentral(
        largura: 700,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(nome, style: Theme.of(context).textTheme.headlineMedium),
                const SizedBox(height: 12),
                if (plano['descricao'] case final String descricao
                    when descricao.isNotEmpty) ...[
                  Text(descricao),
                  const Divider(height: 28),
                ],
                _limitesPlano(context, plano),
              ],
            ),
          ),
          const SizedBox(height: 12),
          if (_planoContratavel(plano))
            FilledButton(
              onPressed: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => CheckoutComercialTela(
                    api: api,
                    tipo: 'ASSINATURA',
                    produtoId: plano['planoId'] as String,
                    nome: nome,
                    preco: valorComercial(context, plano, 'valorMensal'),
                  ),
                ),
              ),
              child: const Text('Revisar contratação'),
            )
          else
            const Aviso('Indisponível para contratação.'),
        ],
      ),
    );
  }
}

class _CompararPlanosTela extends StatefulWidget {
  const _CompararPlanosTela({required this.api, required this.planos});

  final ParallelMeApi api;
  final List<Dados> planos;

  @override
  State<_CompararPlanosTela> createState() => _CompararPlanosTelaState();
}

class _CompararPlanosTelaState extends State<_CompararPlanosTela> {
  late final _selecionados = widget.planos.take(2).toList();

  void _selecionar(Dados plano, bool ativo) {
    setState(() {
      if (ativo && _selecionados.length < 2) {
        _selecionados.add(plano);
      } else if (!ativo) {
        _selecionados.remove(plano);
      }
    });
  }

  Widget _cartao(BuildContext context, Dados plano) => PainelCosmos(
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          plano['nome'] as String,
          style: Theme.of(context).textTheme.titleLarge,
        ),
        const SizedBox(height: 10),
        _limitesPlano(context, plano),
        TextButton(
          onPressed: () => _abrirDetalhePlano(context, widget.api, plano),
          child: const Text('Ver detalhes'),
        ),
      ],
    ),
  );

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Comparar planos')),
    body: ColunaCentral(
      largura: 940,
      children: [
        Text(
          _selecionados.length == 2
              ? 'Desmarque um plano para comparar com outro.'
              : 'Escolha até dois planos para comparar.',
        ),
        const SizedBox(height: 10),
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            for (final plano in widget.planos)
              FilterChip(
                label: Text(plano['nome'] as String),
                selected: _selecionados.contains(plano),
                onSelected:
                    _selecionados.length >= 2 && !_selecionados.contains(plano)
                    ? null
                    : (ativo) => _selecionar(plano, ativo),
              ),
          ],
        ),
        const SizedBox(height: 14),
        if (_selecionados.isEmpty)
          const Aviso('Selecione um plano para começar.'),
        LayoutBuilder(
          builder: (context, caixa) => Wrap(
            spacing: 12,
            runSpacing: 12,
            children: [
              for (final plano in _selecionados)
                SizedBox(
                  width: caixa.maxWidth < 620
                      ? caixa.maxWidth
                      : (caixa.maxWidth - 12) / 2,
                  child: _cartao(context, plano),
                ),
            ],
          ),
        ),
      ],
    ),
  );
}

Widget _atalhoCapacidade(BuildContext context, ParallelMeApi api) =>
    OutlinedButton.icon(
      onPressed: () => Navigator.of(context).push<void>(
        MaterialPageRoute(builder: (_) => _CapacidadeContaTela(api: api)),
      ),
      icon: const Icon(Icons.layers_outlined),
      label: const Text('Ver capacidade de realidades'),
    );

class _CapacidadeContaTela extends StatelessWidget {
  const _CapacidadeContaTela({required this.api});

  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => _ConsultaFinanceiraTela(
    api: api,
    titulo: 'Capacidade de realidades',
    rota: 'api/vidas/capacidade',
    montar: (context, dados) => [
      _Campo(
        'Vagas do plano',
        _quantidadeCreditos(context, dados['vidasIncluidas']),
      ),
      _Campo(
        'Vagas adicionais',
        _quantidadeCreditos(context, dados['vidasAdicionais']),
      ),
      _Campo(
        'Limite total',
        _quantidadeCreditos(context, dados['limiteTotal']),
      ),
      _Campo(
        'Vagas ocupadas',
        _quantidadeCreditos(context, dados['vidasUtilizadas']),
      ),
      _Campo(
        'Vagas disponíveis',
        _quantidadeCreditos(context, dados['vidasDisponiveis']),
      ),
      if (dados['provisoria'] == true)
        const Aviso('A capacidade informada pela API é provisória.'),
      if (dados['podeCriarVida'] == false)
        const Text(
          'A criação de realidades está indisponível para esta conta.',
        ),
    ],
  );
}

class _CicloCreditosTela extends StatelessWidget {
  const _CicloCreditosTela({required this.api});

  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => _ConsultaFinanceiraTela(
    api: api,
    titulo: 'Ciclo de créditos',
    rota: '$_rota/creditos/saldo',
    montar: (context, saldo) {
      final concedidos = saldo['creditosConcedidos'] as int;
      final restantes = saldo['creditosMensaisRestantes'] as int;
      return [
        if (saldo['cicloCreditoId'] != null) ...[
          _Campo('Início', _data(context, saldo['inicioCiclo'])),
          _Campo('Fim', _data(context, saldo['fimCiclo'])),
          _Campo(
            'Concedidos no ciclo',
            _quantidadeCreditos(context, concedidos),
          ),
          _Campo('Restantes do plano', _quantidadeCreditos(context, restantes)),
          if (concedidos > 0) ...[
            const SizedBox(height: 6),
            LinearProgressIndicator(
              value: (restantes / concedidos).clamp(0.0, 1.0).toDouble(),
              semanticsLabel: 'Proporção de créditos restantes no ciclo',
            ),
          ],
        ] else
          const Aviso('Sem ciclo mensal ativo.'),
        const SizedBox(height: 10),
        _Campo(
          'Créditos adicionais',
          _quantidadeCreditos(context, saldo['creditosAdicionais']),
        ),
      ];
    },
  );
}

class _ConsultaFinanceiraTela extends StatefulWidget {
  const _ConsultaFinanceiraTela({
    required this.api,
    required this.titulo,
    required this.rota,
    required this.montar,
  });

  final ParallelMeApi api;
  final String titulo;
  final String rota;
  final List<Widget> Function(BuildContext, Dados) montar;

  @override
  State<_ConsultaFinanceiraTela> createState() =>
      _ConsultaFinanceiraTelaState();
}

class _ConsultaFinanceiraTelaState extends State<_ConsultaFinanceiraTela> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);

  void _atualizar() => setState(() => _dados = widget.api.obter(widget.rota));

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(widget.titulo),
      actions: [
        IconButton(
          onPressed: _atualizar,
          tooltip: 'Atualizar',
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) => ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: widget.montar(context, dados),
            ),
          ),
        ],
      ),
    ),
  );
}

class _RevisarCancelamentoTela extends StatefulWidget {
  const _RevisarCancelamentoTela({required this.api});

  final ParallelMeApi api;

  @override
  State<_RevisarCancelamentoTela> createState() =>
      _RevisarCancelamentoTelaState();
}

class _RevisarCancelamentoTelaState extends State<_RevisarCancelamentoTela> {
  late Future<Dados> _dados = widget.api.obter(_rotaAssinatura);
  bool _ocupada = false;
  String? _erro;

  void _atualizar() => setState(() {
    _erro = null;
    _dados = widget.api.obter(_rotaAssinatura);
  });

  Future<void> _alterar(bool agendar) async {
    if (_ocupada) return;
    if (!agendar) {
      final confirmou = await revisarAcao(
        context,
        titulo: 'Revisar retirada do cancelamento',
        item: 'Assinatura atual',
        efeito: 'O cancelamento agendado será desfeito e a assinatura seguirá as regras de renovação vigentes.',
        confirmar: 'Desfazer cancelamento',
        icone: Icons.event_available_outlined,
      );
      if (!confirmou || !mounted || _ocupada) return;
    }
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      const rota = '$_rotaAssinatura/cancelamento';
      if (agendar) {
        await widget.api.gravar('PUT', rota, {});
      } else {
        await widget.api.excluir(rota);
      }
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            agendar ? 'Cancelamento agendado.' : 'Cancelamento desfeito.',
          ),
        ),
      );
      Navigator.of(context).pop();
    } catch (erro) {
      if (mounted) {
        setState(() {
          _ocupada = false;
          _erro = erro is ApiFalha && erro.status == 409
              ? 'A assinatura mudou ou a alteração está indisponível. Atualize os dados.'
              : erroVisivel(erro);
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupada,
    child: Scaffold(
      appBar: AppBar(title: const Text('Revisar cancelamento')),
      body: Leitura(
        futuro: _dados,
        recarregar: _atualizar,
        montar: (dados) {
          final agendado = dados['cancelamentoAgendado'] == true;
          final fim = DateTime.tryParse(
            dados['dataFimPeriodoAtual'] as String? ?? '',
          );
          final disponivel =
              dados['status'] == 'ATIVA' &&
              dados['renovacaoAutomatica'] != true &&
              fim != null &&
              fim.isAfter(DateTime.now());
          return ColunaCentral(
            largura: 680,
            children: [
              PainelCosmos(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      dados['nomePlano'] as String,
                      style: Theme.of(context).textTheme.headlineSmall,
                    ),
                    const SizedBox(height: 10),
                    _Campo(
                      'Fim do período atual',
                      _data(context, dados['dataFimPeriodoAtual']),
                    ),
                    if (agendado)
                      _Campo(
                        'Cancelamento agendado',
                        _data(context, dados['dataCancelamentoEfetivo']),
                      )
                    else
                      const Text(
                        'Ao agendar, o acesso permanece até o fim do período atual.',
                      ),
                  ],
                ),
              ),
              const SizedBox(height: 12),
              if (_erro case final String erro) ...[
                Aviso(erro, erro: true),
                TextButton(
                  onPressed: _atualizar,
                  child: const Text('Atualizar assinatura'),
                ),
              ],
              if (disponivel)
                AcaoPrincipal(
                  agendado ? 'Desfazer cancelamento' : 'Confirmar agendamento',
                  ocupado: _ocupada,
                  acao: () => _alterar(!agendado),
                )
              else
                const Aviso(
                  'Esta assinatura está indisponível para alteração de cancelamento.',
                ),
            ],
          );
        },
      ),
    ),
  );
}
