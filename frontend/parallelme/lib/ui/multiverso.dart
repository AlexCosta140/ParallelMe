import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'atlas.dart';
import 'capa_realidade.dart';
import 'configuracoes_vida.dart';
import 'conta.dart';
import 'convites.dart';
import 'categorias_realidades.dart';
import 'cosmos.dart';
import 'editor_vida.dart';
import 'missoes.dart';
import 'notificacoes.dart';
import 'realidade.dart';
import 'sugestao_realidade.dart';
import 'travessia.dart';

class MultiversoTela extends StatefulWidget {
  const MultiversoTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<MultiversoTela> createState() => _MultiversoTelaState();
}

class _MultiversoTelaState extends State<MultiversoTela> {
  int _aba = 0;
  bool _incluirInativas = false;
  bool _atlas = false;
  Object? _realidadeAtlas;
  final _travessia = SessaoTravessia();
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

  Future<void> _abrir(String vidaId, String usuarioId) async {
    if (_atlas) _realidadeAtlas = vidaId;
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => RealidadeTela(
          api: widget.api,
          vidaId: vidaId,
          usuarioId: usuarioId,
          atlas: _atlas,
        ),
      ),
    );
    if (mounted) _recarregarVidas();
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

  Future<void> _criar(String usuarioId, {bool assistida = false}) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => assistida
            ? SugestaoRealidadeTela(api: widget.api)
            : EditorVidaTela(api: widget.api),
      ),
    );
    if (id == null || !mounted) return;
    _recarregarVidas();
    await _abrir(id, usuarioId);
  }

  Future<void> _lixeira() async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(builder: (_) => LixeiraVidasTela(api: widget.api)),
    );
    if (mounted) _recarregarVidas();
  }

  Future<void> _categorias() async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => CategoriasRealidadesTela(api: widget.api),
      ),
    );
    if (mounted) _recarregarVidas();
  }

  Future<void> _guia(String usuarioId) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(builder: (_) => GuiaPrimeiraRealidade(api: widget.api)),
    );
    if (!mounted || id == null) return;
    _recarregarVidas();
    await _abrir(id, usuarioId);
  }

  void _mostrarInativas(bool incluir) => setState(() {
    _incluirInativas = incluir;
    _vidas = _carregarVidas();
  });

  @override
  Widget build(BuildContext context) {
    final painel = Leitura(
      futuro: _conta,
      recarregar: _recarregarConta,
      montar: (conta) => switch (_aba) {
        0 => _multiverso(objeto(conta['perfil'])),
        1 => MissoesPainel(api: widget.api),
        2 => NotificacoesPainel(api: widget.api),
        _ => ContaPainel(
          api: widget.api,
          conta: conta,
          recarregar: _recarregarConta,
        ),
      },
    );
    final conteudo = _aba == 0
        ? Column(
            children: [
              Align(
                alignment: Alignment.center,
                child: ConstrainedBox(
                  constraints: const BoxConstraints(maxWidth: 1040),
                  child: Padding(
                    padding: const EdgeInsets.fromLTRB(20, 8, 20, 0),
                    child: Card(
                      child: ListTile(
                        leading: const Icon(
                          Icons.explore_outlined,
                          color: ciano,
                        ),
                        title: const Text('Travessia'),
                        trailing: const Icon(Icons.arrow_outward_rounded),
                        onTap: () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => TravessiaTela(sessao: _travessia),
                          ),
                        ),
                      ),
                    ),
                  ),
                ),
              ),
              Expanded(child: painel),
            ],
          )
        : painel;
    final ampla = MediaQuery.sizeOf(context).width >= 920;
    return Scaffold(
      appBar: AppBar(
        title: const MarcaParallelMe(),
        actions: [
          if (_aba == 0)
            TextButton(
              onPressed: () => setState(() => _atlas = !_atlas),
              child: Text(_atlas ? 'Clássico' : 'Atlas'),
            ),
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

  Widget _multiverso(Dados perfil) => Leitura(
    futuro: _vidas,
    recarregar: _recarregarVidas,
    montar: (dados) {
      final vidas = lista(dados['vidas']);
      final capacidade = objeto(dados['capacidade']);
      final total = capacidade['limiteTotal'] as int?;
      final usadas = capacidade['vidasUtilizadas'] as int?;
      final podeCriar = capacidade['podeCriarVida'] == true;
      final usuarioId = perfil['usuarioId'] as String;
      final unidade = vidas.length == 1 ? 'realidade' : 'realidades';
      final vagas = total != null && usadas != null
          ? '$usadas de $total vagas próprias ocupadas'
          : '${vidas.length} $unidade';
      final limite = capacidade['disponivel'] == true
          ? 'Sua conta está sem vagas disponíveis para criar uma realidade.'
          : 'A API ainda não conseguiu informar o limite desta conta. Atualize para consultar de novo.';
      if (_atlas) {
        return ColunaCentral(
          children: [
            AtlasMultiverso(
              vidas: vidas,
              selecionada: _realidadeAtlas,
              selecionar: (id) => setState(() => _realidadeAtlas = id),
              abrir: (vida) => _abrir(vida['vidaId'] as String, usuarioId),
            ),
            const SizedBox(height: 20),
            Center(
              child: Wrap(
                alignment: WrapAlignment.center,
                crossAxisAlignment: WrapCrossAlignment.center,
                spacing: 10,
                runSpacing: 10,
                children: [
                  FilledButton.icon(
                    onPressed: podeCriar ? () => _criar(usuarioId) : null,
                    icon: const Icon(Icons.add_rounded),
                    label: const Text('Nova realidade'),
                  ),
                  PopupMenuButton<VoidCallback>(
                    tooltip: 'Mais opções do Multiverso',
                    position: PopupMenuPosition.under,
                    onSelected: (acao) => acao(),
                    itemBuilder: (_) => [
                      PopupMenuItem(
                        value: () => _criar(usuarioId, assistida: true),
                        enabled: podeCriar,
                        child: const Text('Imaginar realidade'),
                      ),
                      if (vidas.isEmpty && podeCriar)
                        PopupMenuItem(
                          value: () => _guia(usuarioId),
                          child: const Text('Começar com um guia'),
                        ),
                      PopupMenuItem(
                        value: () =>
                            _responderConvite(perfil['email'] as String),
                        child: const Text('Responder convite'),
                      ),
                      PopupMenuItem(
                        value: _categorias,
                        child: const Text('Categorias'),
                      ),
                      PopupMenuItem(
                        value: () => _mostrarInativas(!_incluirInativas),
                        child: Text(
                          _incluirInativas
                              ? 'Ocultar inativas'
                              : 'Mostrar inativas',
                        ),
                      ),
                      PopupMenuItem(
                        value: _lixeira,
                        child: const Text('Lixeira de realidades'),
                      ),
                    ],
                  ),
                ],
              ),
            ),
            const SizedBox(height: 12),
            Text(vagas, textAlign: TextAlign.center),
            if (!podeCriar) ...[const SizedBox(height: 12), Aviso(limite)],
          ],
        );
      }
      return ColunaCentral(
        children: [
          _Observatorio(nome: perfil['nome'] as String),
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
                    vagas,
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
                    onPressed: _categorias,
                    icon: const Icon(Icons.category_outlined),
                    label: const Text('Categorias'),
                  ),
                  OutlinedButton.icon(
                    onPressed: podeCriar
                        ? () => _criar(usuarioId, assistida: true)
                        : null,
                    icon: const Icon(Icons.auto_awesome_outlined),
                    label: const Text('Imaginar realidade'),
                  ),
                  if (vidas.isEmpty && podeCriar)
                    TextButton.icon(
                      onPressed: () => _guia(usuarioId),
                      icon: const Icon(Icons.explore_outlined),
                      label: const Text('Começar com um guia'),
                    ),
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
                onSelected: _mostrarInativas,
              ),
              TextButton.icon(
                onPressed: _lixeira,
                icon: const Icon(Icons.delete_outline_rounded),
                label: const Text('Lixeira de realidades'),
              ),
            ],
          ),
          const SizedBox(height: 16),
          if (!podeCriar) ...[Aviso(limite), const SizedBox(height: 12)],
          if (vidas.isEmpty)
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
                  for (final vida in vidas)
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
