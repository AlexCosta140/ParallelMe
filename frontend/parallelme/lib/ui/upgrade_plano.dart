part of 'comercial.dart';

class _UpgradePlano extends StatefulWidget {
  const _UpgradePlano({required this.api, required this.assinaturaId});
  final ParallelMeApi api;
  final String assinaturaId;

  @override
  State<_UpgradePlano> createState() => _UpgradePlanoState();
}

class _UpgradePlanoState extends State<_UpgradePlano> {
  String get _caminho => '$_rota/assinaturas/${widget.assinaturaId}/upgrade';
  late Future<List<Dados>> _opcoes = _carregar();
  int _versao = 0;

  Future<List<Dados>> _carregar() async {
    try {
      return await widget.api.listar('$_caminho/opcoes');
    } on ApiFalha catch (erro) {
      if (erro.status == 404) return const [];
      rethrow;
    }
  }

  void _atualizar() => setState(() {
    _opcoes = _carregar();
    _versao++;
  });

  Future<void> _abrirCotacao(String planoId) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _CotacaoUpgrade(
          api: widget.api,
          caminho: _caminho,
          planoId: planoId,
        ),
      ),
    );
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => DefaultTabController(
    length: 2,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Upgrade de plano'),
        actions: [
          IconButton(
            tooltip: 'Atualizar opções e histórico',
            onPressed: _atualizar,
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
        bottom: const TabBar(
          tabs: [
            Tab(text: 'Opções'),
            Tab(text: 'Histórico'),
          ],
        ),
      ),
      body: TabBarView(
        children: [
          Leitura(
            futuro: _opcoes,
            recarregar: _atualizar,
            montar: (opcoes) => ColunaCentral(
              largura: 780,
              children: [
                if (opcoes.isEmpty)
                  const Aviso(
                    'Nenhum upgrade disponível para esta assinatura no momento.',
                  ),
                for (final opcao in opcoes)
                  Card(
                    child: ListTile(
                      leading: const Icon(Icons.upgrade_rounded, color: ciano),
                      title: Text(opcao['nome'] as String),
                      subtitle: Text(
                        "${valorComercial(context, opcao, 'valorProporcional')} neste ciclo",
                      ),
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: () =>
                          _abrirCotacao(opcao['planoDestinoId'] as String),
                    ),
                  ),
              ],
            ),
          ),
          ListaPaginada(
            api: widget.api,
            rota: '$_caminho/transacoes',
            versao: _versao,
            vazia: 'Nenhum pedido de upgrade registrado.',
            montar: (pedidos) => Column(
              children: [
                for (final pedido in pedidos)
                  Card(
                    child: ListTile(
                      title: Text(_estado(pedido['estado'])),
                      subtitle: Text(
                        "${_data(context, pedido['criadoEm'])} · ${valorComercial(context, pedido, 'valor')}",
                      ),
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: () => Navigator.of(context).push<void>(
                        MaterialPageRoute(
                          builder: (_) => _DetalheUpgrade(
                            api: widget.api,
                            rota:
                                "$_caminho/transacoes/${pedido['transacaoId']}",
                          ),
                        ),
                      ),
                    ),
                  ),
              ],
            ),
          ),
        ],
      ),
    ),
  );
}

class _CotacaoUpgrade extends StatefulWidget {
  const _CotacaoUpgrade({
    required this.api,
    required this.caminho,
    required this.planoId,
  });
  final ParallelMeApi api;
  final String caminho;
  final String planoId;

  @override
  State<_CotacaoUpgrade> createState() => _CotacaoUpgradeState();
}

class _CotacaoUpgradeState extends State<_CotacaoUpgrade> {
  late Future<Dados> _dados = _carregar();

  Future<Dados> _carregar() =>
      widget.api.obter('${widget.caminho}/cotacao/${widget.planoId}');

  Future<void> _revisar(Dados cotacao) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => CheckoutComercialTela.upgrade(
          api: widget.api,
          rotaUpgrade: widget.caminho,
          planoId: widget.planoId,
          valorEsperado: cotacao['valorProporcional'] as num,
          nome: cotacao['nome'] as String,
          preco: valorComercial(context, cotacao, 'valorProporcional'),
        ),
      ),
    );
    if (mounted) Navigator.pop(context);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Cotação do upgrade')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (cotacao) => ColunaCentral(
        largura: 740,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  cotacao['nome'] as String,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 12),
                _Campo(
                  'Valor pago no ciclo',
                  valorComercial(context, cotacao, 'valorPagoNoCiclo'),
                ),
                _Campo(
                  'Mensalidade do novo plano',
                  valorComercial(context, cotacao, 'valorMensalDestino'),
                ),
                _Campo(
                  'Fim do ciclo atual',
                  _data(context, cotacao['fimDoCiclo']),
                ),
                const Divider(),
                _Campo(
                  'Valor proporcional do upgrade',
                  valorComercial(context, cotacao, 'valorProporcional'),
                ),
                const SizedBox(height: 12),
                FilledButton(
                  onPressed: () => _revisar(cotacao),
                  child: const Text('Revisar pagamento simulado'),
                ),
              ],
            ),
          ),
        ],
      ),
    ),
  );
}

class _DetalheUpgrade extends StatefulWidget {
  const _DetalheUpgrade({required this.api, required this.rota});
  final ParallelMeApi api;
  final String rota;

  @override
  State<_DetalheUpgrade> createState() => _DetalheUpgradeState();
}

class _DetalheUpgradeState extends State<_DetalheUpgrade> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Detalhe do upgrade')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = widget.api.obter(widget.rota)),
      montar: (pedido) => ColunaCentral(
        largura: 740,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  valorComercial(context, pedido, 'valor'),
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 12),
                _Campo('Situação do upgrade', _estado(pedido['estado'])),
                _Campo(
                  'Situação do pagamento',
                  _estado(pedido['statusPagamento']),
                ),
                _Campo('Criado em', _data(context, pedido['criadoEm'])),
                if (pedido['confirmadoEm'] != null)
                  _Campo(
                    'Confirmado em',
                    _data(context, pedido['confirmadoEm']),
                  ),
                if (pedido['revertidoEm'] != null)
                  _Campo('Revertido em', _data(context, pedido['revertidoEm'])),
                const SizedBox(height: 12),
                const Text('Identificador da transação'),
                SelectableText(pedido['transacaoId'] as String),
              ],
            ),
          ),
        ],
      ),
    ),
  );
}
