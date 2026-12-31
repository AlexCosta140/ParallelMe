import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

const _rota = 'api/privacidade/encerramentos';
const _estados = {
  'PENDENTE': 'Pendente',
  'CONCLUIDO': 'Concluído',
  'CANCELADO': 'Cancelado',
};
const _eventos = {
  'SOLICITADO': 'Pedido registrado',
  'CANCELADO': 'Pedido cancelado',
  'CONCLUIDO': 'Conta encerrada',
};

class EncerramentoContaTela extends StatefulWidget {
  const EncerramentoContaTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<EncerramentoContaTela> createState() => _EncerramentoContaTelaState();
}

class _EncerramentoContaTelaState extends State<EncerramentoContaTela> {
  int _versao = 0;

  Future<void> _abrir([String? id]) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _PedidoTela(api: widget.api, id: id),
      ),
    );
    if (mounted) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Encerramento de conta')),
    body: ListaPaginada(
      api: widget.api,
      rota: _rota,
      versao: _versao,
      vazia: 'Nenhum pedido de encerramento.',
      cabecalho: [
        Align(
          alignment: Alignment.centerLeft,
          child: OutlinedButton(
            onPressed: () => _abrir(),
            child: const Text('Consultar pendências e iniciar pedido'),
          ),
        ),
        const SizedBox(height: 14),
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                title: Text(_estados[item['status']] ?? 'Status indisponível'),
                subtitle: Text(
                  'Criado em ${horarioFormatado(context, item['criadoEm'] as String)}',
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrir(item['encerramentoId'] as String),
              ),
            ),
        ],
      ),
    ),
  );
}

class _PedidoTela extends StatefulWidget {
  const _PedidoTela({required this.api, this.id});
  final ParallelMeApi api;
  final String? id;

  @override
  State<_PedidoTela> createState() => _PedidoTelaState();
}

class _PedidoTelaState extends State<_PedidoTela> {
  late String? _id = widget.id;
  late Future<Dados> _dados = _carregar();
  bool _ocupado = false;
  String? _erro;

  Future<Dados> _carregar() async {
    final id = _id;
    if (id == null)
      return {'prontidao': await widget.api.obter('$_rota/prontidao')};
    final pedido = await widget.api.obter('$_rota/$id');
    final eventos = await widget.api.listar('$_rota/$id/historico');
    return {
      'pedido': pedido,
      'eventos': eventos,
      if (pedido['status'] == 'PENDENTE')
        'prontidao': await widget.api.obter('$_rota/prontidao'),
    };
  }

  Future<void> _executar(Future<void> Function() acao) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await acao();
      if (mounted && widget.api.autenticado)
        setState(() => _dados = _carregar());
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Pedido de encerramento'),
        actions: [
          IconButton(
            tooltip: 'Atualizar',
            icon: const Icon(Icons.refresh_rounded),
            onPressed: _ocupado
                ? null
                : () => setState(() {
                    _erro = null;
                    _dados = _carregar();
                  }),
          ),
        ],
      ),
      body: Leitura(
        futuro: _dados,
        recarregar: () => setState(() => _dados = _carregar()),
        montar: (dados) {
          final pedido = dados['pedido'] as Dados?;
          final prontidao = dados['prontidao'] as Dados?;
          final eventos = dados['eventos'] as List<Dados>? ?? [];
          return ColunaCentral(
            largura: 760,
            children: [
              if (pedido != null)
                PainelCosmos(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        _estados[pedido['status']] ?? 'Status indisponível',
                        style: Theme.of(context).textTheme.titleLarge,
                      ),
                      Text(
                        'Criado em ${horarioFormatado(context, pedido['criadoEm'] as String)}',
                      ),
                      if (pedido['finalizadoEm'] case final String data)
                        Text(
                          'Finalizado em ${horarioFormatado(context, data)}',
                        ),
                    ],
                  ),
                ),
              if (prontidao != null) ...[
                const SizedBox(height: 12),
                _pendencias(prontidao),
              ],
              if (_erro != null) ...[
                const SizedBox(height: 12),
                Aviso(_erro!, erro: true),
              ],
              const SizedBox(height: 12),
              if (pedido == null)
                AcaoPrincipal(
                  'Registrar pedido',
                  ocupado: _ocupado,
                  acao: () async {
                    final confirmou = await revisarAcao(
                      context,
                      titulo: 'Revisar abertura de pedido de encerramento',
                      item: 'Conta do ParallelMe',
                      efeito: 'A abertura inicia o pedido. A confirmação final será feita separadamente.',
                      confirmar: 'Registrar pedido',
                      icone: Icons.person_outline_rounded,
                    );
                    if (!confirmou || !mounted) return;
                    await _executar(() async {
                      final resultado = objeto(
                        await widget.api.gravar('POST', _rota, {}),
                      );
                      if (mounted) _id = resultado['encerramentoId'] as String;
                    });
                  },
                )
              else if (prontidao != null) ...[
                AcaoPrincipal(
                  'Revisar e confirmar encerramento',
                  ocupado: _ocupado,
                  acao: prontidao['podeEncerrar'] == true
                      ? () async {
                          final confirmou = await revisarAcao(
                            context,
                            titulo: 'Revisar encerramento definitivo',
                            item: 'Conta do ParallelMe',
                            efeito: 'A confirmação com sua senha encerrará o acesso a esta conta.',
                            confirmar: 'Continuar para confirmar',
                            icone: Icons.person_off_outlined,
                          );
                          if (!confirmou || !mounted) return;
                          final senha = await showDialog<String>(
                            context: context,
                            builder: (_) => const _ConfirmarEncerramento(),
                          );
                          if (senha != null && mounted) {
                            await _executar(
                              () =>
                                  widget.api.confirmarEncerramento(_id!, senha),
                            );
                          }
                        }
                      : null,
                ),
                TextButton(
                  onPressed: _ocupado
                      ? null
                      : () async {
                          final aceito = await revisarAcao(
                            context,
                            titulo: 'Cancelar pedido',
                            item: 'Pedido de encerramento da conta',
                            efeito: 'Sua conta permanecerá ativa.',
                            confirmar: 'Cancelar pedido',
                            icone: Icons.person_outline_rounded,
                          );
                          if (aceito && mounted)
                            await _executar(() async {
                              await widget.api.excluir('$_rota/$_id');
                            });
                        },
                  child: const Text('Cancelar pedido'),
                ),
              ],
              if (eventos.isNotEmpty) ...[
                const SizedBox(height: 16),
                Text(
                  'Histórico',
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                for (final evento in eventos)
                  ListTile(
                    title: Text(
                      _eventos[evento['acao']] ??
                          (evento['acao'] as String)
                              .replaceAll('_', ' ')
                              .toLowerCase(),
                    ),
                    subtitle: Text(
                      horarioFormatado(context, evento['dataEvento'] as String),
                    ),
                  ),
              ],
            ],
          );
        },
      ),
    ),
  );

  Widget _pendencias(Dados dados) {
    final financeiro = objeto(dados['financeiro']);
    return PainelCosmos(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text('Pendências', style: Theme.of(context).textTheme.titleLarge),
          if (dados['podeEncerrar'] == true)
            const Text('Conta apta para solicitar a confirmação.'),
          if (dados['administradorAtivo'] == true)
            const Text('Há um vínculo administrativo ativo.'),
          if ((dados['vidasPendentes'] as int) > 0)
            TextButton(
              onPressed: _ocupado
                  ? null
                  : () => Navigator.of(context).push<void>(
                      MaterialPageRoute(
                        builder: (_) => Scaffold(
                          appBar: AppBar(
                            title: const Text('Realidades pendentes'),
                          ),
                          body: ListaPaginada(
                            api: widget.api,
                            rota: '$_rota/vidas-pendentes',
                            vazia: 'Nenhuma realidade pendente.',
                            montar: (vidas) => Column(
                              children: [
                                for (final vida in vidas)
                                  Card(
                                    child: ListTile(
                                      title: Text(vida['nome'] as String),
                                      subtitle: Text(
                                        switch (vida['statusVida']) {
                                          1 => 'Ativa',
                                          2 => 'Inativa',
                                          3 => 'Na lixeira',
                                          _ => 'Status indisponível',
                                        },
                                      ),
                                    ),
                                  ),
                              ],
                            ),
                          ),
                        ),
                      ),
                    ),
              child: Text('Realidades pendentes · ${dados['vidasPendentes']}'),
            ),
          if (financeiro['temPendencias'] == true)
            TextButton(
              onPressed: _ocupado
                  ? null
                  : () => Navigator.of(context).push<void>(
                      MaterialPageRoute(
                        builder: (_) => _PendenciasFinanceiras(api: widget.api),
                      ),
                    ),
              child: const Text('Consultar pendências financeiras'),
            ),
        ],
      ),
    );
  }
}

class _ConfirmarEncerramento extends StatefulWidget {
  const _ConfirmarEncerramento();

  @override
  State<_ConfirmarEncerramento> createState() => _ConfirmarEncerramentoState();
}

class _ConfirmarEncerramentoState extends State<_ConfirmarEncerramento> {
  final _senha = TextEditingController();
  bool _confirmou = false;

  @override
  void dispose() {
    _senha.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => AlertDialog(
    title: const Text('Encerrar a conta?'),
    content: SingleChildScrollView(
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          const Text(
            'A confirmação encerra a conta e desconecta todos os dispositivos. Esta ação é definitiva.',
          ),
          const SizedBox(height: 12),
          TextField(
            controller: _senha,
            obscureText: true,
            autocorrect: false,
            enableSuggestions: false,
            maxLength: 1024,
            decoration: const InputDecoration(
              labelText: 'Senha atual',
              counterText: '',
            ),
            onChanged: (_) => setState(() {}),
          ),
          CheckboxListTile(
            contentPadding: EdgeInsets.zero,
            value: _confirmou,
            title: const Text('Confirmo o encerramento definitivo'),
            onChanged: (valor) => setState(() => _confirmou = valor == true),
          ),
        ],
      ),
    ),
    actions: [
      TextButton(
        onPressed: () => Navigator.of(context).pop(),
        child: const Text('Voltar'),
      ),
      FilledButton(
        onPressed: _confirmou && _senha.text.isNotEmpty
            ? () => Navigator.of(context).pop(_senha.text)
            : null,
        child: const Text('Encerrar conta'),
      ),
    ],
  );
}

class _PendenciasFinanceiras extends StatefulWidget {
  const _PendenciasFinanceiras({required this.api});
  final ParallelMeApi api;

  @override
  State<_PendenciasFinanceiras> createState() => _PendenciasFinanceirasState();
}

class _PendenciasFinanceirasState extends State<_PendenciasFinanceiras> {
  late Future<Dados> _dados = _carregar();

  Future<Dados> _carregar() =>
      widget.api.obter('$_rota/pendencias-financeiras');

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Pendências financeiras')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (dados) => ColunaCentral(
        largura: 680,
        children: [
          if (dados['temPendencias'] != true)
            const Aviso('Nenhuma pendência financeira para o encerramento.'),
          for (final campo in const {
            'assinaturas': 'Assinaturas',
            'vidasAdicionais': 'Vidas adicionais',
            'pacotesEspaco': 'Pacotes de espaço',
            'pagamentos': 'Pagamentos',
            'estornos': 'Estornos',
          }.entries)
            if (dados[campo.key] case final int quantidade when quantidade > 0)
              Card(
                child: ListTile(
                  title: Text(campo.value),
                  trailing: Text(
                    MaterialLocalizations.of(context).formatDecimal(quantidade),
                  ),
                ),
              ),
        ],
      ),
    ),
  );
}
