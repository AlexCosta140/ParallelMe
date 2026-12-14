import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'preferencias_visuais.dart';

const _rota = 'api/comercial';

String _valor(BuildContext context, Dados dados, String chave) {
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
    length: 3,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Planos e pagamentos'),
        bottom: const TabBar(
          isScrollable: true,
          tabs: [
            Tab(text: 'Minha assinatura'),
            Tab(text: 'Planos'),
            Tab(text: 'Pagamentos'),
          ],
        ),
      ),
      body: TabBarView(
        children: [
          _Assinatura(api: api),
          _Planos(api: api),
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
  static const _caminho = '$_rota/assinatura';
  late Future<Dados?> _dados = _carregar();
  bool _ocupado = false;
  String? _erro;

  Future<Dados?> _carregar() async {
    try {
      return await widget.api.obter(_caminho);
    } on ApiFalha catch (erro) {
      if (erro.status == 404) return null;
      rethrow;
    }
  }

  Future<void> _alterar(bool agendar) async {
    if (_ocupado) return;
    final confirmado = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text(
          agendar ? 'Agendar cancelamento?' : 'Desfazer cancelamento?',
        ),
        content: Text(
          agendar
              ? 'A assinatura ficará disponível até o fim do período vigente.'
              : 'A assinatura deixará de ter um cancelamento agendado.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Voltar'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(context, true),
            child: const Text('Confirmar'),
          ),
        ],
      ),
    );
    if (!mounted || confirmado != true || _ocupado) return;

    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      if (agendar) {
        await widget.api.gravar('PUT', '$_caminho/cancelamento', {});
      } else {
        await widget.api.excluir('$_caminho/cancelamento');
      }
      if (mounted) setState(() => _dados = _carregar());
    } catch (erro) {
      if (mounted) {
        setState(
          () => _erro = erro is ApiFalha && erro.status == 409
              ? 'O agendamento do cancelamento está indisponível para esta assinatura no momento.'
              : erroVisivel(erro),
        );
      }
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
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
                if (podeAgendar) ...[
                  const SizedBox(height: 12),
                  OutlinedButton(
                    onPressed: _ocupado ? null : () => _alterar(!agendado),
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
          if (_erro != null) Aviso(_erro!, erro: true),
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
                _Campo('Mensalidade', _valor(context, plano, 'valorMensal')),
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
                if (plano['disponivelParaVenda'] != true)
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
                  _valor(context, item, 'valor'),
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
