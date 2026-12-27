import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'arquivos_realidade.dart';
import 'bifurcacoes.dart';
import 'capa_realidade.dart';
import 'configuracoes_vida.dart';
import 'conta.dart';
import 'convites.dart';
import 'conversas.dart';
import 'categorias_realidades.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'editor_vida.dart';
import 'fuso_conta.dart';
import 'missoes.dart';
import 'notificacoes.dart';
import 'participacao_ui.dart';
import 'participantes.dart';
import 'primeiros_passos.dart';
import 'pesquisa_vida.dart';
import 'preferencias_visuais.dart';
import 'realidade.dart';
import 'registros_vida.dart';
import 'sugestao_realidade.dart';

part 'acoes_rapidas_multiverso.dart';
part 'atividade_multiverso.dart';
part 'atividade_recente_multiverso.dart';
part 'central_multiverso.dart';
part 'colaboracao_multiverso.dart';
part 'explorar_realidades.dart';
part 'pesquisa_multiverso.dart';
part 'simulador_multiverso.dart';

class MultiversoTela extends StatefulWidget {
  const MultiversoTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<MultiversoTela> createState() => _MultiversoTelaState();
}

class _MultiversoTelaState extends State<MultiversoTela> {
  int _aba = 0;
  bool _incluirInativas = false;
  String? _ultimaRealidadeId;
  late Future<Dados> _conta = widget.api.obterConta();
  late Future<Dados> _vidas = _carregarVidas();

  Future<Dados> _carregarVidas() => widget.api.obter(
    _incluirInativas ? 'api/vidas?incluirInativas=true' : 'api/vidas',
  );

  void _recarregarConta() => setState(() => _conta = widget.api.obterConta());
  void _recarregarVidas() => setState(() => _vidas = _carregarVidas());
  void _selecionar(int aba) {
    if (_aba == aba) return;
    setState(() => _aba = aba);
    if (aba != 0) _recarregarConta();
  }

  Future<void> _abrir(
    String vidaId,
    String usuarioId, {
    bool primeira = false,
  }) async {
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => RealidadeTela(
          api: widget.api,
          vidaId: vidaId,
          usuarioId: usuarioId,
          apresentarPrimeirosRegistros: primeira,
        ),
      ),
    );
    if (mounted) {
      setState(() {
        _ultimaRealidadeId = vidaId;
        _vidas = _carregarVidas();
      });
    }
  }

  Future<void> _responderConvite(String email) async {
    final aceito = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => ResponderConviteTela(api: widget.api, email: email),
      ),
    );
    if (aceito == null || !mounted) return;
    if (aceito) _recarregarVidas();
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(
          aceito
              ? 'Convite aceito. Consulte suas realidades no Multiverso.'
              : 'Convite recusado.',
        ),
      ),
    );
  }

  Future<void> _criar(
    String usuarioId, {
    bool primeira = false,
  }) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => primeira
            ? PrimeiraRealidadeTela(api: widget.api)
            : EditorVidaTela(api: widget.api),
      ),
    );
    if (id == null || !mounted) return;
    _recarregarVidas();
    await _abrir(id, usuarioId, primeira: primeira);
  }

  Future<void> _abrirSimulador(
    String usuarioId,
    List<Dados> ativas,
    bool podeCriar, {
    required bool primeira,
  }) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => _SimuladorMultiversoTela(
          api: widget.api,
          vidas: ativas,
          podeCriar: podeCriar,
        ),
      ),
    );
    if (!mounted) return;
    _recarregarVidas();
    if (id != null) await _abrir(id, usuarioId, primeira: primeira);
  }

  Future<void> _lixeira() async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(builder: (_) => LixeiraVidasTela(api: widget.api)),
    );
    if (mounted) _recarregarVidas();
  }

  @override
  Widget build(BuildContext context) {
    final conteudo = Leitura(
      futuro: _conta,
      recarregar: _recarregarConta,
      montar: (conta) => switch (_aba) {
        0 => _multiverso(conta),
        1 => MissoesPainel(api: widget.api),
        2 => NotificacoesPainel(api: widget.api),
        _ => ContaPainel(
          api: widget.api,
          conta: conta,
          recarregar: _recarregarConta,
        ),
      },
    );
    final ampla = MediaQuery.sizeOf(context).width >= 920;
    return Scaffold(
      appBar: AppBar(
        title: const MarcaParallelMe(),
        actions: [
          IconButton(
            onPressed: () {
              _recarregarConta();
              if (_aba == 0) _recarregarVidas();
            },
            tooltip: 'Atualizar',
            icon: const Icon(Icons.refresh_rounded),
          ),
          const SizedBox(width: 8),
        ],
      ),
      body: ampla
          ? Row(
              children: [
                SafeArea(
                  top: false,
                  child: NavigationRail(
                    extended: true,
                    backgroundColor: Theme.of(context).colorScheme.surface,
                    selectedIndex: _aba,
                    onDestinationSelected: _selecionar,
                    destinations: const [
                      NavigationRailDestination(
                        icon: Icon(Icons.all_inclusive_rounded),
                        label: Text('Multiverso'),
                      ),
                      NavigationRailDestination(
                        icon: Icon(Icons.flag_outlined),
                        label: Text('Missões Reais'),
                      ),
                      NavigationRailDestination(
                        icon: Icon(Icons.notifications_outlined),
                        label: Text('Notificações'),
                      ),
                      NavigationRailDestination(
                        icon: Icon(Icons.person_outline_rounded),
                        label: Text('Minha conta'),
                      ),
                    ],
                  ),
                ),
                const VerticalDivider(width: 1, color: borda),
                Expanded(child: conteudo),
              ],
            )
          : conteudo,
      bottomNavigationBar: ampla
          ? null
          : NavigationBar(
              selectedIndex: _aba,
              onDestinationSelected: _selecionar,
              destinations: const [
                NavigationDestination(
                  icon: Icon(Icons.all_inclusive_rounded),
                  label: 'Multiverso',
                ),
                NavigationDestination(
                  icon: Icon(Icons.flag_outlined),
                  label: 'Missões',
                ),
                NavigationDestination(
                  icon: Icon(Icons.notifications_outlined),
                  label: 'Notificações',
                ),
                NavigationDestination(
                  icon: Icon(Icons.person_outline_rounded),
                  label: 'Minha conta',
                ),
              ],
            ),
    );
  }

  Widget _multiverso(Dados conta) => Leitura(
    futuro: _vidas,
    recarregar: _recarregarVidas,
    montar: (dados) {
      final perfil = objeto(conta['perfil']);
      final onboarding = conta['onboarding'];
      final vidas = lista(dados['vidas']);
      final capacidade = objeto(dados['capacidade']);
      final total = capacidade['limiteTotal'] as int?;
      final usadas = capacidade['vidasUtilizadas'] as int?;
      final podeCriar = capacidade['podeCriarVida'] == true;
      final primeira = vidas.isEmpty && (usadas ?? 0) == 0;
      final usuarioId = perfil['usuarioId'] as String;
      final ativas = vidas.where((vida) => vida['statusVida'] == 1).toList();
      final ultima = ativas
          .where((vida) => vida['vidaId'] == _ultimaRealidadeId)
          .firstOrNull;
      final unidade = vidas.length == 1 ? 'realidade' : 'realidades';
      return ColunaCentral(
        children: [
          _Observatorio(nome: perfil['nome'] as String),
          if (conta['temPoliticasPendentes'] == true) ...[
            const SizedBox(height: 14),
            Card(
              child: ListTile(
                leading: const Icon(Icons.verified_user_outlined),
                title: const Text('Termos e privacidade'),
                subtitle: const Text('Há documentos pendentes de aceite.'),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () async {
                  await abrirPoliticasPendentes(context, widget.api);
                  if (mounted) _recarregarConta();
                },
              ),
            ),
          ],
          if (ultima != null) ...[
            const SizedBox(height: 14),
            Card(
              child: ListTile(
                leading: Icon(iconeVida(ultima['icone']), color: ciano),
                title: Text(ultima['nome'] as String),
                subtitle: const Text('Retomar última realidade aberta'),
                trailing: const Icon(Icons.arrow_forward_rounded),
                onTap: () => _abrir(ultima['vidaId'] as String, usuarioId),
              ),
            ),
          ],
          if (primeira && podeCriar) ...[
            const SizedBox(height: 14),
            PainelCosmos(
              child: ListTile(
                contentPadding: EdgeInsets.zero,
                leading: const Icon(Icons.explore_outlined, color: ciano),
                title: const Text('Criar primeira realidade'),
                subtitle: const Text(
                  'Escolha um caminho que você gostaria de explorar.',
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _criar(usuarioId, primeira: true),
              ),
            ),
          ],
          if (ativas.isNotEmpty) ...[
            const SizedBox(height: 14),
            Wrap(
              spacing: 10,
              runSpacing: 8,
              children: [
                FilledButton.tonalIcon(
                  onPressed: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => _AcoesRapidasTela(
                        api: widget.api,
                        usuarioId: usuarioId,
                        vidas: ativas,
                      ),
                    ),
                  ),
                  icon: const Icon(Icons.add_rounded),
                  label: const Text('Criar e registrar'),
                ),
                OutlinedButton.icon(
                  onPressed: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => _BuscarMultiversoTela(
                        api: widget.api,
                        usuario: usuarioId,
                        vidas: ativas,
                      ),
                    ),
                  ),
                  icon: const Icon(Icons.search_rounded),
                  label: const Text('Buscar no Multiverso'),
                ),
                OutlinedButton.icon(
                  onPressed: () async {
                    await Navigator.of(context).push<void>(
                      MaterialPageRoute(
                        builder: (_) => _CentralMultiversoTela(
                          api: widget.api,
                          usuarioId: usuarioId,
                          vidas: ativas,
                          abrirRealidade: (vida) =>
                              _abrir(vida['vidaId'] as String, usuarioId),
                          responderConvite: () =>
                              _responderConvite(perfil['email'] as String),
                        ),
                      ),
                    );
                    if (mounted) _recarregarVidas();
                  },
                  icon: const Icon(Icons.dashboard_outlined),
                  label: const Text('Central de Controle'),
                ),
              ],
            ),
          ],
          if (onboarding is Dados &&
              (onboarding['percentualProgresso'] as num? ?? 0) < 100 &&
              lista(onboarding['etapas']).isNotEmpty) ...[
            const SizedBox(height: 14),
            CartaoPrimeirosPassos(
              api: widget.api,
              progresso: onboarding,
              aoVoltar: _recarregarConta,
            ),
          ],
          const SizedBox(height: 25),
          Wrap(
            alignment: WrapAlignment.spaceBetween,
            crossAxisAlignment: WrapCrossAlignment.center,
            spacing: 18,
            runSpacing: 14,
            children: [
              Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    'Minhas realidades',
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                  const SizedBox(height: 5),
                  Text(
                    total != null && usadas != null
                        ? '$usadas de $total vagas próprias ocupadas'
                        : '${vidas.length} $unidade',
                    style: TextStyle(
                      color: Theme.of(context).colorScheme.onSurfaceVariant,
                    ),
                  ),
                ],
              ),
              Wrap(
                spacing: 10,
                runSpacing: 10,
                children: [
                  OutlinedButton.icon(
                    onPressed: () =>
                        _responderConvite(perfil['email'] as String),
                    icon: const Icon(Icons.mail_outline_rounded),
                    label: const Text('Responder convite'),
                  ),
                  OutlinedButton.icon(
                    onPressed: () async {
                      await Navigator.of(context).push<void>(
                        MaterialPageRoute(
                          builder: (_) =>
                              CategoriasRealidadesTela(api: widget.api, usuarioId: usuarioId),
                        ),
                      );
                      if (mounted) _recarregarVidas();
                    },
                    icon: const Icon(Icons.category_outlined),
                    label: const Text('Categorias'),
                  ),
                  if (podeCriar || ativas.isNotEmpty)
                    OutlinedButton.icon(
                      onPressed: () => _abrirSimulador(
                        usuarioId,
                        ativas,
                        podeCriar,
                        primeira: primeira,
                      ),
                      icon: const Icon(Icons.auto_awesome_outlined),
                      label: const Text('Simulador Quântico'),
                    ),
                  if (!primeira)
                    FilledButton.icon(
                      onPressed: podeCriar ? () => _criar(usuarioId) : null,
                      icon: const Icon(Icons.add_rounded),
                      label: const Text('Nova realidade'),
                    ),
                ],
              ),
            ],
          ),
          const SizedBox(height: 10),
          Wrap(
            spacing: 10,
            runSpacing: 8,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              FilterChip(
                label: const Text('Mostrar inativas'),
                selected: _incluirInativas,
                onSelected: (incluir) => setState(() {
                  _incluirInativas = incluir;
                  _vidas = _carregarVidas();
                }),
              ),
              if (vidas.isNotEmpty || (usadas ?? 0) > 0)
                TextButton.icon(
                  onPressed: () async {
                    await Navigator.of(context).push<void>(
                      MaterialPageRoute(
                        builder: (_) => _ExplorarRealidadesTela(
                          api: widget.api,
                          abrir: (vida) => _abrir(vida['vidaId'] as String, usuarioId),
                        ),
                      ),
                    );
                    if (mounted) _recarregarVidas();
                  },
                  icon: const Icon(Icons.grid_view_rounded),
                  label: const Text('Explorar realidades'),
                ),
              TextButton.icon(
                onPressed: _lixeira,
                icon: const Icon(Icons.delete_outline_rounded),
                label: const Text('Lixeira de realidades'),
              ),
            ],
          ),
          const SizedBox(height: 16),
          if (!podeCriar) ...[
            Aviso(
              capacidade['disponivel'] == true
                  ? 'Sua conta está sem vagas disponíveis para criar uma realidade.'
                  : 'A API ainda não conseguiu informar o limite desta conta. Atualize para consultar de novo.',
            ),
            const SizedBox(height: 12),
          ],
          if (vidas.isEmpty && !(primeira && podeCriar))
            PainelCosmos(
              child: Text(
                podeCriar
                    ? 'Crie sua primeira realidade para guardar histórias e memórias.'
                    : 'Você ainda não tem realidades ativas.',
              ),
            ),
          LayoutBuilder(
            builder: (context, area) {
              final colunas = area.maxWidth >= 940
                  ? 3
                  : area.maxWidth >= 580
                  ? 2
                  : 1;
              final largura = (area.maxWidth - (colunas - 1) * 14) / colunas;
              return Wrap(
                spacing: 14,
                runSpacing: 14,
                children: [
                  for (final vida in vidas.take(6))
                    SizedBox(
                      width: largura,
                      child: _Portal(
                        api: widget.api,
                        vida: vida,
                        abrir: () =>
                            _abrir(vida['vidaId'] as String, usuarioId),
                      ),
                    ),
                ],
              );
            },
          ),
        ],
      );
    },
  );
}

class _Observatorio extends StatelessWidget {
  const _Observatorio({required this.nome});
  final String nome;

  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, area) {
      final compacta = area.maxWidth < 590;
      final tema = Theme.of(context).textTheme;
      return ClipRRect(
        borderRadius: BorderRadius.circular(24),
        child: Stack(
          children: [
            const Positioned.fill(
              child: ArteOrbital(alinhamento: Alignment(.74, -.3)),
            ),
            const Positioned.fill(
              child: DecoratedBox(
                decoration: BoxDecoration(
                  gradient: LinearGradient(
                    colors: [
                      Color(0xF3030612),
                      Color(0xB0030612),
                      Color(0x08030612),
                    ],
                  ),
                ),
              ),
            ),
            Container(
              width: double.infinity,
              constraints: BoxConstraints(minHeight: compacta ? 238 : 318),
              padding: EdgeInsets.all(compacta ? 22 : 34),
              decoration: BoxDecoration(
                border: Border.all(color: ciano.withValues(alpha: .25)),
                borderRadius: BorderRadius.circular(24),
              ),
              child: Align(
                alignment: Alignment.centerLeft,
                child: ConstrainedBox(
                  constraints: const BoxConstraints(maxWidth: 530),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      const Icon(Icons.blur_on_rounded, color: ciano, size: 29),
                      const SizedBox(height: 18),
                      Text(
                        'Meu Multiverso',
                        style:
                            (compacta
                                    ? tema.headlineMedium
                                    : tema.headlineLarge)
                                ?.copyWith(color: const Color(0xFFEEF4FF)),
                      ),
                      const SizedBox(height: 12),
                      Text(
                        'Olá, $nome. Que realidade você quer explorar?',
                        style: tema.bodyLarge?.copyWith(
                          color: const Color(0xFFEEF4FF),
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ],
        ),
      );
    },
  );
}

class _Portal extends StatelessWidget {
  const _Portal({required this.api, required this.vida, required this.abrir});
  final ParallelMeApi api;
  final Dados vida;
  final VoidCallback abrir;

  @override
  Widget build(BuildContext context) {
    final proprietaria = vida['souProprietario'] == true;
    final inativa = vida['statusVida'] == 2;
    final cor = corVida(vida['cor'], padrao: proprietaria ? ciano : violeta);
    final categoria = vida['categoria'];
    final descricao = vida['descricao'] as String?;
    return Card(
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: abrir,
        child: Padding(
          padding: const EdgeInsets.all(18),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (vida['imagemCapaUrl'] != null)
                CapaRealidade(
                  key: ValueKey("${vida['vidaId']}:${vida['versaoRegistro']}"),
                  api: api,
                  rotaVida: "api/vidas/${vida['vidaId']}",
                  altura: 112,
                ),
              Container(
                width: 46,
                height: 46,
                decoration: BoxDecoration(
                  shape: BoxShape.circle,
                  color: cor.withValues(alpha: .09),
                  border: Border.all(color: cor.withValues(alpha: .45)),
                ),
                child: Icon(iconeVida(vida['icone']), color: cor),
              ),
              const SizedBox(height: 14),
              Text(
                vida['nome'] as String,
                maxLines: 2,
                overflow: TextOverflow.ellipsis,
                style: Theme.of(context).textTheme.titleLarge,
              ),
              if (descricao != null && descricao.isNotEmpty) ...[
                const SizedBox(height: 7),
                Text(descricao, maxLines: 2, overflow: TextOverflow.ellipsis),
              ],
              const SizedBox(height: 14),
              Row(
                children: [
                  Expanded(
                    child: Text(
                      inativa
                          ? 'Inativa'
                          : categoria is Dados
                          ? categoria['nome'] as String
                          : proprietaria
                          ? 'Minha realidade'
                          : 'Compartilhada',
                      style: TextStyle(
                        color: Theme.of(context).colorScheme.onSurfaceVariant,
                      ),
                    ),
                  ),
                  Icon(Icons.arrow_outward_rounded, color: cor, size: 21),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}
