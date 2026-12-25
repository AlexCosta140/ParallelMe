import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import '../api/uuid.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'preferencias_visuais.dart';

part 'consultas_financeiras_usuario.dart';
part 'contratos_adicionais.dart';
part 'downgrade_plano.dart';
part 'upgrade_plano.dart';
part 'vidas_adicionais.dart';

const _rota = 'api/comercial';

String valorComercial(BuildContext context, Dados dados, String chave) {
  final valor = dados[chave] as num?;
  if (valor == null) return 'Preço indisponível';
  final moeda = dados['moeda'];
  final totalCentavos = (valor.abs() * 100).round();
  final centavos = (totalCentavos % 100).toString().padLeft(2, '0');
  final inteiro = MaterialLocalizations.of(
    context,
  ).formatDecimal(totalCentavos ~/ 100);
  final sinal = valor < 0 ? '-' : '';
  final prefixo = moeda == 'BRL' ? r'R$' : moeda;
  return '$prefixo $sinal$inteiro,$centavos';
}

String _estado(Object? codigo) => switch (codigo) {
  'ATIVA' => 'Ativa',
  'EM_ATRASO' => 'Em atraso',
  'AGUARDANDO_PAGAMENTO' => 'Aguardando pagamento',
  String texto when texto.isNotEmpty =>
    texto[0].toUpperCase() +
        texto.substring(1).toLowerCase().replaceAll('_', ' '),
  _ => 'Indisponível',
};

String _data(BuildContext context, Object? valor) {
  final data = valor is String ? DateTime.tryParse(valor) : null;
  return data == null ? 'Indisponível' : dataPreferida(context, data);
}

class ComercialTela extends StatelessWidget {
  const ComercialTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => DefaultTabController(
    length: 4,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Planos e pagamentos'),
        bottom: const TabBar(
          isScrollable: true,
          tabs: [
            Tab(text: 'Minha assinatura'),
            Tab(text: 'Planos'),
            Tab(text: 'Créditos'),
            Tab(text: 'Pagamentos'),
          ],
        ),
      ),
      body: TabBarView(
        children: [
          _Assinatura(api: api),
          _Planos(api: api),
          _Creditos(api: api),
          _Pagamentos(api: api),
        ],
      ),
    ),
  );
}

class _Assinatura extends StatefulWidget {
  const _Assinatura({required this.api});
  final ParallelMeApi api;

  @override
  State<_Assinatura> createState() => _AssinaturaState();
}

class _AssinaturaState extends State<_Assinatura> {
  static const _caminho = _rotaAssinatura;
  late Future<Dados?> _dados = _carregar();

  Future<Dados?> _carregar() async {
    try {
      return await widget.api.obter(_caminho);
    } on ApiFalha catch (erro) {
      if (erro.status == 404) return null;
      rethrow;
    }
  }

  Future<void> _revisarCancelamento() async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _RevisarCancelamentoTela(api: widget.api),
      ),
    );
    if (mounted) setState(() => _dados = _carregar());
  }

  @override
  Widget build(BuildContext context) => Leitura<Dados?>(
    futuro: _dados,
    recarregar: () => setState(() => _dados = _carregar()),
    montar: (assinatura) {
      if (assinatura == null) {
        return ColunaCentral(
          children: [
            const Aviso('Você ainda não tem uma assinatura vigente.'),
            _atalhoCapacidade(context, widget.api),
            TextButton(
              onPressed: () => DefaultTabController.of(context).animateTo(1),
              child: const Text('Consultar planos'),
            ),
          ],
        );
      }
      final agendado = assinatura['cancelamentoAgendado'] == true;
      final automatica = assinatura['renovacaoAutomatica'] == true;
      final fim = DateTime.tryParse(
        assinatura['dataFimPeriodoAtual'] as String? ?? '',
      );
      final podeAgendar =
          assinatura['status'] == 'ATIVA' &&
          !automatica &&
          fim != null &&
          fim.isAfter(DateTime.now());
      return ColunaCentral(
        largura: 780,
        children: [
          _atalhoCapacidade(context, widget.api),
          const SizedBox(height: 10),
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  assinatura['nomePlano'] as String,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 12),
                _Campo('Situação', _estado(assinatura['status'])),
                _Campo(
                  'Contratação',
                  _data(context, assinatura['dataContratacao']),
                ),
                if (fim != null)
                  _Campo(
                    'Fim do período atual',
                    _data(context, assinatura['dataFimPeriodoAtual']),
                  ),
                _Campo(
                  'Renovação automática',
                  automatica ? 'Ativada' : 'Desativada',
                ),
                if (agendado)
                  _Campo(
                    'Cancelamento agendado',
                    _data(context, assinatura['dataCancelamentoEfetivo']),
                  ),
                if (!automatica) ...[
                  const SizedBox(height: 12),
                  FilledButton.tonal(
                    onPressed: () async {
                      await Navigator.of(context).push<void>(
                        MaterialPageRoute(
                          builder: (_) => _Renovacao(
                            api: widget.api,
                            assinaturaId: assinatura['assinaturaId'] as String,
                            nomePlano: assinatura['nomePlano'] as String,
                          ),
                        ),
                      );
                      if (mounted) setState(() => _dados = _carregar());
                    },
                    child: const Text('Consultar renovação'),
                  ),
                ],
                if (!automatica)
                  OutlinedButton.icon(
                    onPressed: () async {
                      await Navigator.of(context).push<void>(
                        MaterialPageRoute(
                          builder: (_) => _UpgradePlano(
                            api: widget.api,
                            assinaturaId: assinatura['assinaturaId'] as String,
                          ),
                        ),
                      );
                      if (mounted) setState(() => _dados = _carregar());
                    },
                    icon: const Icon(Icons.upgrade_rounded),
                    label: const Text('Upgrade de plano'),
                  ),
                if (!automatica)
                  OutlinedButton.icon(
                    onPressed: () async {
                      await Navigator.of(context).push<void>(
                        MaterialPageRoute(
                          builder: (_) => _DowngradePlano(
                            api: widget.api,
                            assinaturaId: assinatura['assinaturaId'] as String,
                          ),
                        ),
                      );
                      if (mounted) setState(() => _dados = _carregar());
                    },
                    icon: const Icon(Icons.arrow_downward_rounded),
                    label: const Text('Mudar para um plano menor'),
                  ),
                OutlinedButton.icon(
                  onPressed: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => _VidasAdicionais(api: widget.api),
                    ),
                  ),
                  icon: const Icon(Icons.add_circle_outline_rounded),
                  label: const Text('Vidas adicionais'),
                ),
                OutlinedButton.icon(
                  onPressed: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => ContratosAdicionaisTela(api: widget.api),
                    ),
                  ),
                  icon: const Icon(Icons.receipt_long_outlined),
                  label: const Text('Contratos adicionais'),
                ),
                if (podeAgendar) ...[
                  const SizedBox(height: 12),
                  OutlinedButton(
                    onPressed: _revisarCancelamento,
                    child: Text(
                      agendado
                          ? 'Desfazer cancelamento'
                          : 'Agendar cancelamento',
                    ),
                  ),
                ],
              ],
            ),
          ),
        ],
      );
    },
  );
}

class _Planos extends StatefulWidget {
  const _Planos({required this.api});
  final ParallelMeApi api;

  @override
  State<_Planos> createState() => _PlanosState();
}

class _PlanosState extends State<_Planos> {
  late Future<List<Dados>> _dados = widget.api.listar('$_rota/planos');

  @override
  Widget build(BuildContext context) => Leitura(
    futuro: _dados,
    recarregar: () =>
        setState(() => _dados = widget.api.listar('$_rota/planos')),
    montar: (planos) => ColunaCentral(
      largura: 860,
      children: [
        if (planos.isEmpty)
          const Aviso('Nenhum plano disponível para consulta.'),
        if (planos.length >= 2) ...[
          OutlinedButton.icon(
            onPressed: () => Navigator.of(context).push<void>(
              MaterialPageRoute(
                builder: (_) =>
                    _CompararPlanosTela(api: widget.api, planos: planos),
              ),
            ),
            icon: const Icon(Icons.compare_arrows_rounded),
            label: const Text('Comparar planos'),
          ),
          const SizedBox(height: 12),
        ],
        for (final plano in planos) ...[
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  plano['nome'] as String,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                if (plano['descricao'] case final String descricao
                    when descricao.isNotEmpty)
                  Text(descricao),
                const SizedBox(height: 12),
                _Campo(
                  'Mensalidade',
                  valorComercial(context, plano, 'valorMensal'),
                ),
                _Campo(
                  'Vidas incluídas',
                  "${plano['quantidadeVidasIncluidas']}",
                ),
                if (plano['franquiaCreditos'] case final num creditos)
                  _Campo(
                    'Franquia de créditos',
                    MaterialLocalizations.of(
                      context,
                    ).formatDecimal(creditos.toInt()),
                  ),
                TextButton.icon(
                  onPressed: () =>
                      _abrirDetalhePlano(context, widget.api, plano),
                  icon: const Icon(Icons.info_outline_rounded),
                  label: const Text('Ver detalhes do plano'),
                ),
                if (plano['disponivelParaVenda'] == true &&
                    plano['valorMensal'] != null) ...[
                  const SizedBox(height: 12),
                  OutlinedButton(
                    onPressed: () => Navigator.of(context).push<void>(
                      MaterialPageRoute(
                        builder: (_) => CheckoutComercialTela(
                          api: widget.api,
                          tipo: 'ASSINATURA',
                          produtoId: plano['planoId'] as String,
                          nome: plano['nome'] as String,
                          preco: valorComercial(context, plano, 'valorMensal'),
                        ),
                      ),
                    ),
                    child: const Text('Revisar contratação'),
                  ),
                ] else
                  const Text('Indisponível para contratação'),
              ],
            ),
          ),
          const SizedBox(height: 12),
        ],
      ],
    ),
  );
}

class _Pagamentos extends StatelessWidget {
  const _Pagamentos({required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => ListaPaginada(
    api: api,
    rota: '$_rota/pagamentos',
    vazia: 'Nenhuma transação registrada.',
    montar: (pagamentos) => Column(
      children: [
        for (final item in pagamentos)
          Card(
            child: ListTile(
              leading: const Icon(Icons.receipt_outlined, color: ciano),
              title: Text(_estado(item['tipoOrigem'])),
              subtitle: Text(
                "${_data(context, item['dataCriacao'])} · ${_estado(item['statusTransacao'])}",
              ),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) =>
                      _Pagamento(api: api, id: item['transacaoId'] as String),
                ),
              ),
            ),
          ),
      ],
    ),
  );
}

class _Pagamento extends StatefulWidget {
  const _Pagamento({required this.api, required this.id});
  final ParallelMeApi api;
  final String id;

  @override
  State<_Pagamento> createState() => _PagamentoState();
}

class _PagamentoState extends State<_Pagamento> {
  late Future<Dados> _dados = _carregar();

  Future<Dados> _carregar() =>
      widget.api.obter('$_rota/pagamentos/${widget.id}');

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Detalhe da transação')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (item) => ColunaCentral(
        largura: 760,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  valorComercial(context, item, 'valor'),
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 12),
                _Campo('Origem', _estado(item['tipoOrigem'])),
                _Campo('Situação', _estado(item['statusTransacao'])),
                _Campo('Registrada em', _data(context, item['dataCriacao'])),
                if (item['dataConfirmacao'] != null)
                  _Campo(
                    'Confirmada em',
                    _data(context, item['dataConfirmacao']),
                  ),
                const SizedBox(height: 8),
                const Text('Identificador da transação'),
                SelectableText(widget.id),
              ],
            ),
          ),
          if (item['tipoOrigem'] == 'VIDA_ADICIONAL' ||
              item['tipoOrigem'] == 'ARMAZENAMENTO') ...[
            const SizedBox(height: 12),
            OutlinedButton.icon(
              onPressed: () => Navigator.of(context).push<void>(MaterialPageRoute(
                builder: (_) => _ConciliacaoPagamento(api: widget.api, id: widget.id),
              )),
              icon: const Icon(Icons.receipt_long_outlined),
              label: const Text('Consultar conciliação'),
            ),
          ],
        ],
      ),
    ),
  );
}

class _ConciliacaoPagamento extends StatefulWidget {
  const _ConciliacaoPagamento({required this.api, required this.id});
  final ParallelMeApi api;
  final String id;

  @override
  State<_ConciliacaoPagamento> createState() => _ConciliacaoPagamentoState();
}

class _ConciliacaoPagamentoState extends State<_ConciliacaoPagamento> {
  late Future<Dados?> _dados = _carregar();

  Future<Dados?> _carregar() async {
    try {
      return await widget.api.obter('$_rota/adicionais/${Uri.encodeComponent(widget.id)}/conciliacao');
    } on ApiFalha catch (erro) {
      if (erro.status == 404) return null;
      rethrow;
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Conciliação do pagamento')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (caso) => ColunaCentral(
        largura: 680,
        children: [
          if (caso == null)
            const Aviso('Nenhum caso de conciliação disponível para esta transação.')
          else
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  _Campo('Situação', switch (caso['estado']) {
                    'PENDENTE' => 'Pendente',
                    'EM_ANALISE' => 'Em análise',
                    'EM_ESTORNO' => 'Estorno em andamento',
                    'ESTORNO_FALHOU' => 'Estorno não concluído',
                    'RESOLVIDA' => 'Resolvida',
                    _ => 'Indisponível',
                  }),
                  _Campo('Valor', valorComercial(context, caso, 'valor')),
                  _Campo('Aberta em', _data(context, caso['abertaEm'])),
                ],
              ),
            ),
        ],
      ),
    ),
  );
}

class _Campo extends StatelessWidget {
  const _Campo(this.rotulo, this.valor);
  final String rotulo;
  final String valor;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 4),
    child: Text('$rotulo · $valor'),
  );
}

String _quantidadeCreditos(BuildContext context, Object? valor) => valor is int
    ? MaterialLocalizations.of(context).formatDecimal(valor)
    : 'Indisponível';

class _Creditos extends StatefulWidget {
  const _Creditos({required this.api});
  final ParallelMeApi api;

  @override
  State<_Creditos> createState() => _CreditosState();
}

class _CreditosState extends State<_Creditos> {
  late Future<Dados> _saldo = _carregar();

  Future<Dados> _carregar() => widget.api.obter('$_rota/creditos/saldo');

  void _atualizar() => setState(() => _saldo = _carregar());

  Future<void> _abrirPacotes() async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => Scaffold(
          appBar: AppBar(title: const Text('Pacotes de créditos')),
          body: _PacotesCreditos(api: widget.api),
        ),
      ),
    );
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => ColunaCentral(
    largura: 860,
    children: [
      FutureBuilder<Dados>(
        future: _saldo,
        builder: (context, estado) {
          if (estado.connectionState != ConnectionState.done) {
            return const LinearProgressIndicator();
          }
          if (estado.hasError) {
            return Aviso(erroVisivel(estado.error), erro: true);
          }
          final saldo = estado.data!;
          final mensais = saldo['creditosMensaisRestantes'] as int;
          final adicionais = saldo['creditosAdicionais'] as int;
          return PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Créditos disponíveis',
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                const SizedBox(height: 8),
                Text(
                  _quantidadeCreditos(context, mensais + adicionais),
                  style: Theme.of(
                    context,
                  ).textTheme.headlineLarge?.copyWith(color: ciano),
                ),
                _Campo(
                  'Restantes do plano',
                  _quantidadeCreditos(context, mensais),
                ),
                _Campo('Adicionais', _quantidadeCreditos(context, adicionais)),
                if (saldo['cicloCreditoId'] != null) ...[
                  const Divider(),
                  _Campo(
                    'Concedidos no ciclo',
                    _quantidadeCreditos(context, saldo['creditosConcedidos']),
                  ),
                  _Campo(
                    'Período',
                    "${_data(context, saldo['inicioCiclo'])} a ${_data(context, saldo['fimCiclo'])}",
                  ),
                ] else
                  const Text('Sem ciclo mensal ativo.'),
              ],
            ),
          );
        },
      ),
      const SizedBox(height: 12),
      Wrap(
        spacing: 8,
        runSpacing: 8,
        children: [
          FilledButton.tonalIcon(
            onPressed: _abrirPacotes,
            icon: const Icon(Icons.add_circle_outline_rounded),
            label: const Text('Ver pacotes'),
          ),
          OutlinedButton.icon(
            onPressed: () => Navigator.of(context).push<void>(
              MaterialPageRoute(
                builder: (_) => _ExtratoCreditos(api: widget.api),
              ),
            ),
            icon: const Icon(Icons.receipt_long_outlined),
            label: const Text('Histórico de consumo'),
          ),
          OutlinedButton.icon(
            onPressed: () => Navigator.of(context).push<void>(
              MaterialPageRoute(
                builder: (_) => _CicloCreditosTela(api: widget.api),
              ),
            ),
            icon: const Icon(Icons.date_range_outlined),
            label: const Text('Ciclo de créditos'),
          ),
          IconButton(
            onPressed: _atualizar,
            tooltip: 'Atualizar saldo',
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
    ],
  );
}

class _ExtratoCreditos extends StatelessWidget {
  const _ExtratoCreditos({required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Histórico de consumo')),
    body: ListaPaginada(
      api: api,
      rota: '$_rota/creditos/consumo',
      vazia: 'Nenhum consumo de créditos registrado.',
      montar: (operacoes) => Column(
        children: [
          for (final operacao in operacoes)
            Card(
              child: ListTile(
                leading: const Icon(Icons.bolt_outlined, color: ciano),
                title: Text(_estado(operacao['status'])),
                subtitle: Text(
                  [
                    _data(context, operacao['dataInicio']),
                    if (operacao['creditosConsumidos'] != null)
                      "${_quantidadeCreditos(context, operacao['creditosConsumidos'])} créditos consumidos"
                    else
                      "${_quantidadeCreditos(context, operacao['creditosReservados'])} créditos reservados",
                  ].join(' · '),
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => Navigator.of(context).push<void>(
                  MaterialPageRoute(
                    builder: (_) => _ConsumoCredito(operacao: operacao),
                  ),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}

class _ConsumoCredito extends StatelessWidget {
  const _ConsumoCredito({required this.operacao});
  final Dados operacao;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Detalhe do consumo')),
    body: ColunaCentral(
      largura: 740,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                _estado(operacao['status']),
                style: Theme.of(context).textTheme.headlineSmall,
              ),
              const SizedBox(height: 12),
              _Campo(
                'Créditos reservados',
                _quantidadeCreditos(context, operacao['creditosReservados']),
              ),
              if (operacao['creditosConsumidos'] != null)
                _Campo(
                  'Créditos consumidos',
                  _quantidadeCreditos(context, operacao['creditosConsumidos']),
                ),
              _Campo('Início', _data(context, operacao['dataInicio'])),
              if (operacao['dataConclusao'] != null)
                _Campo('Conclusão', _data(context, operacao['dataConclusao'])),
              const SizedBox(height: 12),
              const Text('Identificador da operação'),
              SelectableText(operacao['operacaoId'] as String),
            ],
          ),
        ),
      ],
    ),
  );
}

class _PacotesCreditos extends StatelessWidget {
  const _PacotesCreditos({required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => ListaPaginada(
    api: api,
    rota: '$_rota/creditos/pacotes',
    vazia: 'Nenhum pacote de créditos disponível.',
    montar: (pacotes) => Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        for (final pacote in pacotes) ...[
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  pacote['nome'] as String,
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                if (pacote['descricao'] case final String descricao
                    when descricao.isNotEmpty)
                  Text(descricao),
                _Campo(
                  'Créditos',
                  MaterialLocalizations.of(
                    context,
                  ).formatDecimal(pacote['quantidadeCreditos'] as int),
                ),
                _Campo('Preço', valorComercial(context, pacote, 'valor')),
                const SizedBox(height: 8),
                OutlinedButton(
                  onPressed: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => CheckoutComercialTela(
                        api: api,
                        tipo: 'CREDITOS',
                        produtoId: pacote['pacoteCreditoId'] as String,
                        nome: pacote['nome'] as String,
                        preco: valorComercial(context, pacote, 'valor'),
                      ),
                    ),
                  ),
                  child: const Text('Revisar compra'),
                ),
              ],
            ),
          ),
          const SizedBox(height: 12),
        ],
      ],
    ),
  );
}

class CheckoutComercialTela extends StatefulWidget {
  CheckoutComercialTela({
    super.key,
    required this.api,
    required String tipo,
    required String produtoId,
    required this.nome,
    required this.preco,
  }) : rotaPedido = '$_rota/checkout',
       dadosPedido = {'tipo': tipo, 'produtoId': produtoId};

  CheckoutComercialTela.espaco({
    super.key,
    required this.api,
    required int pacoteId,
    required num valor,
    required this.nome,
    required this.preco,
  }) : rotaPedido = '$_rota/armazenamento/compras',
       dadosPedido = {'pacoteId': pacoteId, 'valor': valor};

  CheckoutComercialTela.renovacao({
    super.key,
    required this.api,
    required String assinaturaId,
    required this.nome,
  }) : rotaPedido = '$_rota/assinaturas/$assinaturaId/renovacao/checkout',
       dadosPedido = const {},
       preco = null;

  CheckoutComercialTela.adicionais({
    super.key,
    required this.api,
    required String rotaAdicionais,
    required String versao,
    required num valorEsperado,
    required this.nome,
    required this.preco,
  }) : rotaPedido = '$rotaAdicionais/checkout',
       dadosPedido = {'versao': versao, 'valorEsperado': valorEsperado};

  CheckoutComercialTela.upgrade({
    super.key,
    required this.api,
    required String rotaUpgrade,
    required String planoId,
    required num valorEsperado,
    required this.nome,
    required this.preco,
  }) : rotaPedido = '$rotaUpgrade/checkout',
       dadosPedido = {'planoId': planoId, 'valorEsperado': valorEsperado};

  CheckoutComercialTela.downgrade({
    super.key,
    required this.api,
    required String rotaMudanca,
  }) : rotaPedido = '$rotaMudanca/checkout',
       dadosPedido = const {},
       nome = 'Próximo ciclo no novo plano',
       preco = null;

  CheckoutComercialTela.vidas({
    super.key,
    required this.api,
    required int vagas,
    required num valor,
    required this.preco,
  }) : rotaPedido = '$_rotaVidasAdicionais/compras',
       dadosPedido = {'vagas': vagas, 'valor': valor},
       nome = vagas == 1 ? '1 vaga adicional' : '$vagas vagas adicionais';

  final ParallelMeApi api;
  final String rotaPedido;
  final Dados dadosPedido;
  final String nome;
  final String? preco;

  @override
  State<CheckoutComercialTela> createState() => _CheckoutState();
}

class _CheckoutState extends State<CheckoutComercialTela> {
  final _idempotencia = novoUuid();
  Dados? _pedido;
  bool _ocupado = false;
  String? _erro;

  Future<void> _executar(Future<void> Function() acao) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await acao();
    } catch (erro) {
      if (mounted) {
        setState(
          () => _erro =
              erro is ApiFalha &&
                  (erro.codigo == 'VAGAS_WEB_ESTADO_INCOMPATIVEL' ||
                      erro.codigo == 'UPGRADE_COTACAO_OU_ESTADO_ALTERADO' ||
                      erro.codigo == 'COMPRA_ESPACO_REQUER_NOVA_COTACAO' ||
                      erro.codigo ==
                          'RENOVACAO_ADICIONAIS_ESTADO_OU_PRECO_ALTERADO')
              ? 'O pedido precisa de uma nova cotação. Volte e revise os valores.'
              : erroVisivel(erro),
        );
      }
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _criar() => _executar(() async {
    final pedido = objeto(
      await widget.api.gravar('POST', widget.rotaPedido, {
        ...widget.dadosPedido,
        'idempotencia': _idempotencia,
      }),
    );
    if (mounted) setState(() => _pedido = pedido);
  });

  Future<void> _simular(Dados pedido, bool aprovar) => _executar(() async {
    final id = pedido['transacaoId'] as String;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar resultado do pagamento simulado',
      item: aprovar ? 'Aprovação simulada' : 'Recusa simulada',
      efeito: 'O resultado será registrado no ambiente de simulação, sem cobrança real.',
      confirmar: 'Aplicar simulação',
      icone: Icons.receipt_long_outlined,
    );
    if (!confirmou || !mounted) return;
    await widget.api.gravar('POST', '$_rota/pagamentos/$id/simulacao', {
      'aprovar': aprovar,
    });
    if (!mounted) return;
    setState(
      () => _pedido = {...pedido, 'status': aprovar ? 'PAGA' : 'RECUSADA'},
    );
  });

  Future<void> _consultar(Dados pedido) => _executar(() async {
    final id = pedido['transacaoId'] as String;
    final dados = await widget.api.obter('$_rota/pagamentos/$id');
    if (mounted)
      setState(() => _pedido = {...pedido, 'status': dados['statusTransacao']});
  });

  @override
  Widget build(BuildContext context) {
    final pedido = _pedido;
    final simulado = pedido?['simulado'] == true;
    final status = pedido?['status'];
    final expira = DateTime.tryParse(pedido?['dataExpiracao'] as String? ?? '');
    final aguardando = status == 'AGUARDANDO_PAGAMENTO';
    final expirado = expira != null && !expira.isAfter(DateTime.now());
    return PopScope(
      canPop: !_ocupado,
      child: Scaffold(
        appBar: AppBar(title: const Text('Revisão do pedido')),
        body: ColunaCentral(
          largura: 720,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    widget.nome,
                    style: Theme.of(context).textTheme.headlineSmall,
                  ),
                  const SizedBox(height: 12),
                  _Campo(
                    'Valor',
                    pedido == null
                        ? widget.preco ?? 'Disponível após criar o pedido'
                        : valorComercial(context, pedido, 'valor'),
                  ),
                  if (pedido != null) ...[
                    _Campo(
                      'Situação',
                      expirado && aguardando
                          ? 'Prazo de pagamento encerrado'
                          : _estado(status),
                    ),
                    const SizedBox(height: 8),
                    const Text('Identificador da transação'),
                    SelectableText(pedido['transacaoId'] as String),
                  ],
                ],
              ),
            ),
            const SizedBox(height: 12),
            if (pedido == null || simulado)
              const Aviso(
                'Ambiente de simulação. Nenhum dinheiro será movimentado.',
              ),
            if (pedido != null && !simulado)
              const Aviso(
                'O pagamento simulado está indisponível neste ambiente.',
              ),
            if (_erro != null) Aviso(_erro!, erro: true),
            if (_ocupado) const LinearProgressIndicator(),
            const SizedBox(height: 12),
            if (pedido == null)
              FilledButton(
                onPressed: _ocupado ? null : _criar,
                child: const Text('Criar pedido'),
              )
            else if (simulado)
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  if (aguardando && !expirado) ...[
                    FilledButton(
                      onPressed: _ocupado ? null : () => _simular(pedido, true),
                      child: const Text('Simular aprovação'),
                    ),
                    OutlinedButton(
                      onPressed: _ocupado
                          ? null
                          : () => _simular(pedido, false),
                      child: const Text('Simular recusa'),
                    ),
                  ],
                  TextButton(
                    onPressed: _ocupado ? null : () => _consultar(pedido),
                    child: const Text('Atualizar situação'),
                  ),
                ],
              ),
          ],
        ),
      ),
    );
  }
}

class _Renovacao extends StatefulWidget {
  const _Renovacao({
    required this.api,
    required this.assinaturaId,
    required this.nomePlano,
  });

  final ParallelMeApi api;
  final String assinaturaId;
  final String nomePlano;

  @override
  State<_Renovacao> createState() => _RenovacaoState();
}

class _RenovacaoState extends State<_Renovacao> {
  String get _caminho => '$_rota/assinaturas/${widget.assinaturaId}/renovacao';
  late Future<Dados?> _dados = _carregar();

  Future<Dados?> _carregar() async {
    try {
      return await widget.api.obter(_caminho);
    } on ApiFalha catch (erro) {
      if (erro.status == 404) return null;
      rethrow;
    }
  }

  void _atualizar() => setState(() => _dados = _carregar());

  Future<void> _renovar() async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => CheckoutComercialTela.renovacao(
          api: widget.api,
          assinaturaId: widget.assinaturaId,
          nome: widget.nomePlano,
        ),
      ),
    );
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => DefaultTabController(
    length: 3,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Renovação'),
        actions: [
          IconButton(
            tooltip: 'Atualizar situação da renovação',
            onPressed: _atualizar,
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
        bottom: const TabBar(
          tabs: [
            Tab(text: 'Situação'),
            Tab(text: 'Ciclos'),
            Tab(text: 'Histórico'),
          ],
        ),
      ),
      body: Leitura<Dados?>(
        futuro: _dados,
        recarregar: _atualizar,
        montar: (dados) {
          if (dados == null) {
            return const ColunaCentral(
              children: [
                Aviso(
                  'A renovação pelo ParallelMe está indisponível para esta assinatura.',
                ),
              ],
            );
          }
          return TabBarView(
            children: [
              ColunaCentral(
                largura: 760,
                children: [
                  PainelCosmos(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          widget.nomePlano,
                          style: Theme.of(context).textTheme.headlineSmall,
                        ),
                        const SizedBox(height: 12),
                        _Campo('Situação', _estado(dados['status'])),
                        if (dados['fimPeriodoPago'] != null)
                          _Campo(
                            'Período pago até',
                            _data(context, dados['fimPeriodoPago']),
                          ),
                        if (dados['fimTolerancia'] != null)
                          _Campo(
                            'Prazo de tolerância',
                            _data(context, dados['fimTolerancia']),
                          ),
                        if (dados['diaCobrancaOriginal'] != null)
                          _Campo(
                            'Dia de cobrança original',
                            "${dados['diaCobrancaOriginal']}",
                          ),
                        const SizedBox(height: 12),
                        if (dados['cancelamentoAgendado'] == true)
                          const Aviso(
                            'Há um cancelamento agendado para esta assinatura.',
                          )
                        else if (dados['checkoutDisponivel'] == true)
                          FilledButton(
                            onPressed: _renovar,
                            child: const Text('Revisar renovação simulada'),
                          )
                        else
                          const Aviso(
                            'A renovação está indisponível no momento.',
                          ),
                        TextButton.icon(
                          onPressed: () async {
                            await Navigator.of(context).push<void>(
                              MaterialPageRoute(
                                builder: (_) => _AdicionaisRenovacao(
                                  api: widget.api,
                                  rota: '$_caminho/adicionais',
                                  checkoutDisponivel:
                                      dados['checkoutDisponivel'] == true,
                                ),
                              ),
                            );
                            if (mounted) _atualizar();
                          },
                          icon: const Icon(Icons.tune_rounded),
                          label: const Text('Adicionais do próximo ciclo'),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
              ListaPaginada(
                api: widget.api,
                rota: '$_caminho/ciclos',
                vazia: 'Nenhum ciclo de assinatura registrado.',
                montar: (ciclos) => Column(
                  children: [
                    for (final ciclo in ciclos)
                      Card(
                        child: ListTile(
                          leading: const Icon(
                            Icons.date_range_outlined,
                            color: ciano,
                          ),
                          title: Text("Ciclo ${ciclo['numero']}"),
                          subtitle: Text(
                            "${_data(context, ciclo['inicio'])} a ${_data(context, ciclo['fim'])} · ${_estado(ciclo['status'])}",
                          ),
                          trailing: const Icon(Icons.chevron_right_rounded),
                          onTap: () => Navigator.of(context).push<void>(
                            MaterialPageRoute(
                              builder: (_) => _CicloRenovacao(
                                api: widget.api,
                                rota: "$_caminho/ciclos/${ciclo['id']}",
                              ),
                            ),
                          ),
                        ),
                      ),
                  ],
                ),
              ),
              ListaPaginada(
                api: widget.api,
                rota: '$_caminho/historico',
                vazia: 'Nenhum evento de assinatura registrado.',
                montar: (eventos) => Column(
                  children: [
                    for (final evento in eventos)
                      Card(
                        child: ListTile(
                          leading: const Icon(
                            Icons.history_rounded,
                            color: ciano,
                          ),
                          title: Text(_estado(evento['evento'])),
                          subtitle: Text(
                            [
                              _data(context, evento['dataEvento']),
                              if (evento['statusAnterior'] != null)
                                'Anterior: ${_estado(evento['statusAnterior'])}',
                              if (evento['statusNovo'] != null)
                                'Novo: ${_estado(evento['statusNovo'])}',
                            ].join(' · '),
                          ),
                        ),
                      ),
                  ],
                ),
              ),
            ],
          );
        },
      ),
    ),
  );
}

class _CicloRenovacao extends StatefulWidget {
  const _CicloRenovacao({required this.api, required this.rota});
  final ParallelMeApi api;
  final String rota;

  @override
  State<_CicloRenovacao> createState() => _CicloRenovacaoState();
}

class _CicloRenovacaoState extends State<_CicloRenovacao> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Ciclo da assinatura')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = widget.api.obter(widget.rota)),
      montar: (ciclo) => ColunaCentral(
        largura: 760,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  "Ciclo ${ciclo['numero']}",
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 12),
                _Campo('Situação', _estado(ciclo['status'])),
                _Campo('Início', _data(context, ciclo['inicio'])),
                _Campo('Fim', _data(context, ciclo['fim'])),
                _Campo('Valor', valorComercial(context, ciclo, 'valor')),
                if (ciclo['pagoEm'] != null)
                  _Campo('Pago em', _data(context, ciclo['pagoEm'])),
              ],
            ),
          ),
        ],
      ),
    ),
  );
}

class _AdicionaisRenovacao extends StatefulWidget {
  const _AdicionaisRenovacao({
    required this.api,
    required this.rota,
    required this.checkoutDisponivel,
  });

  final ParallelMeApi api;
  final String rota;
  final bool checkoutDisponivel;

  @override
  State<_AdicionaisRenovacao> createState() => _AdicionaisRenovacaoState();
}

class _AdicionaisRenovacaoState extends State<_AdicionaisRenovacao> {
  final _vagas = TextEditingController();
  final _form = GlobalKey<FormState>();
  late Future<Dados> _dados = _carregar();
  int? _pacote;
  String? _nomePacote;
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _vagas.dispose();
    super.dispose();
  }

  Future<Dados> _carregar() async {
    final dados = await widget.api.obter(widget.rota);
    if (mounted) _preencher(dados);
    return dados;
  }

  void _preencher(Dados dados) {
    _vagas.text = "${dados['vagas']}";
    _pacote = dados['pacoteEspacoId'] as int?;
    _nomePacote = null;
  }

  Future<void> _escolher() async {
    final pacote = await Navigator.of(context).push<Dados>(
      MaterialPageRoute(
        builder: (_) => _SelecionarPacoteRenovacao(api: widget.api),
      ),
    );
    if (mounted && pacote != null) {
      setState(() {
        _pacote = pacote['pacoteEspacoId'] as int;
        _nomePacote = pacote['nome'] as String;
      });
    }
  }

  Future<void> _salvarECotar(Dados anterior) async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final vagas = int.parse(_vagas.text.trim());
    final pacote = _pacote;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar adicionais da renovação',
      item: 'Seleção de renovação',
      efeito: 'O resumo da renovação será recalculado com esta seleção.',
      confirmar: 'Revisar cotação',
      icone: Icons.event_repeat_outlined,
      dados: [
        ('Vagas adicionais', vagas.toString()),
        ('Pacote de espaço', pacote == null ? 'Nenhum' : 'Selecionado'),
      ],
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final atual =
          vagas == anterior['vagas'] && pacote == anterior['pacoteEspacoId']
          ? anterior
          : objeto(
              await widget.api.gravar('PUT', widget.rota, {
                'vagas': vagas,
                'pacoteEspacoId': pacote,
                'versao': anterior['versao'],
              }),
            );
      if (!mounted) return;
      setState(() => _dados = Future.value(atual));
      await Navigator.of(context).push<void>(
        MaterialPageRoute(
          builder: (_) => _CotacaoAdicionais(
            api: widget.api,
            rota: widget.rota,
            selecao: atual,
            checkoutDisponivel: widget.checkoutDisponivel,
          ),
        ),
      );
      if (mounted) setState(() => _dados = _carregar());
    } catch (erro) {
      if (mounted) {
        setState(
          () => _erro = erro is ApiFalha && erro.status == 409
              ? 'A seleção ou o catálogo mudou, ou os adicionais estão indisponíveis. Recarregue a seleção antes de tentar de novo.'
              : erroVisivel(erro),
        );
      }
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Adicionais do próximo ciclo')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (selecao) => ColunaCentral(
        largura: 760,
        children: [
          PainelCosmos(
            child: Form(
              key: _form,
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  TextFormField(
                    controller: _vagas,
                    enabled: !_ocupado,
                    keyboardType: TextInputType.number,
                    decoration: const InputDecoration(
                      labelText: 'Quantidade de vidas adicionais',
                    ),
                    validator: (texto) {
                      final n = int.tryParse(texto?.trim() ?? '');
                      return n == null || n < 0 || n > 50
                          ? 'Informe uma quantidade de 0 a 50.'
                          : null;
                    },
                  ),
                  const SizedBox(height: 12),
                  _Campo(
                    'Pacote de espaço',
                    _nomePacote ??
                        (_pacote == null ? 'Nenhum' : 'Pacote $_pacote'),
                  ),
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      OutlinedButton(
                        onPressed: _ocupado ? null : _escolher,
                        child: const Text('Escolher pacote'),
                      ),
                      if (_pacote != null)
                        TextButton(
                          onPressed: _ocupado
                              ? null
                              : () => setState(() {
                                  _pacote = null;
                                  _nomePacote = null;
                                }),
                          child: const Text('Remover pacote'),
                        ),
                    ],
                  ),
                  const SizedBox(height: 12),
                  FilledButton(
                    onPressed: _ocupado ? null : () => _salvarECotar(selecao),
                    child: const Text('Salvar e ver cotação'),
                  ),
                ],
              ),
            ),
          ),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            TextButton(
              onPressed: _ocupado
                  ? null
                  : () => setState(() {
                      _erro = null;
                      _dados = _carregar();
                    }),
              child: const Text('Recarregar seleção'),
            ),
          ],
        ],
      ),
    ),
  );
}

class _SelecionarPacoteRenovacao extends StatelessWidget {
  const _SelecionarPacoteRenovacao({required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Pacotes de espaço')),
    body: ListaPaginada(
      api: api,
      rota: '$_rota/armazenamento/pacotes',
      vazia: 'Nenhum pacote de espaço disponível.',
      montar: (pacotes) => Column(
        children: [
          for (final pacote in pacotes)
            Card(
              child: ListTile(
                leading: const Icon(Icons.storage_rounded, color: ciano),
                title: Text(pacote['nome'] as String),
                subtitle: Text(
                  valorComercial(context, {
                    ...pacote,
                    'moeda': 'BRL',
                  }, 'valorMensal'),
                ),
                onTap: () => Navigator.pop(context, pacote),
              ),
            ),
        ],
      ),
    ),
  );
}

class _CotacaoAdicionais extends StatefulWidget {
  const _CotacaoAdicionais({
    required this.api,
    required this.rota,
    required this.selecao,
    required this.checkoutDisponivel,
  });
  final ParallelMeApi api;
  final String rota;
  final Dados selecao;
  final bool checkoutDisponivel;

  @override
  State<_CotacaoAdicionais> createState() => _CotacaoAdicionaisState();
}

class _CotacaoAdicionaisState extends State<_CotacaoAdicionais> {
  late Future<Dados> _cotacao = _carregar();

  Future<Dados> _carregar() async {
    final cotacao = await widget.api.obter('${widget.rota}/cotacao');
    final atual = await widget.api.obter(widget.rota);
    if (atual['versao'] != widget.selecao['versao'] ||
        cotacao['vagas'] != widget.selecao['vagas'] ||
        cotacao['pacoteEspacoId'] != widget.selecao['pacoteEspacoId']) {
      throw const ApiFalha(
        'A seleção mudou. Volte para revisar os adicionais.',
      );
    }
    return cotacao;
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Cotação da renovação')),
    body: Leitura(
      futuro: _cotacao,
      recarregar: () => setState(() => _cotacao = _carregar()),
      montar: (cotacao) {
        final versao = widget.selecao['versao'] as String?;
        final temAdicionais =
            (cotacao['vagas'] as int) > 0 || cotacao['pacoteEspacoId'] != null;
        return ColunaCentral(
          largura: 720,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  _Campo(
                    'Plano',
                    valorComercial(context, cotacao, 'valorPlano'),
                  ),
                  _Campo(
                    "Vidas adicionais (${cotacao['vagas']})",
                    valorComercial(context, cotacao, 'valorVagas'),
                  ),
                  _Campo(
                    'Pacote de espaço',
                    valorComercial(context, cotacao, 'valorEspaco'),
                  ),
                  const Divider(),
                  _Campo('Total', valorComercial(context, cotacao, 'total')),
                  const SizedBox(height: 12),
                  if (widget.checkoutDisponivel &&
                      temAdicionais &&
                      versao != null)
                    FilledButton(
                      onPressed: () => Navigator.of(context).push<void>(
                        MaterialPageRoute(
                          builder: (_) => CheckoutComercialTela.adicionais(
                            api: widget.api,
                            rotaAdicionais: widget.rota,
                            versao: versao,
                            valorEsperado: cotacao['total'] as num,
                            nome: 'Renovação com adicionais',
                            preco: valorComercial(context, cotacao, 'total'),
                          ),
                        ),
                      ),
                      child: const Text('Revisar pagamento simulado'),
                    )
                  else if (!temAdicionais)
                    const Text(
                      'Seleção sem adicionais. A renovação do plano está na aba Situação.',
                    )
                  else
                    const Aviso(
                      'O pagamento da renovação está indisponível no momento.',
                    ),
                ],
              ),
            ),
          ],
        );
      },
    ),
  );
}
