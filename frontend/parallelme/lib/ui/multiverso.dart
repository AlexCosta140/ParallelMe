import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'conta.dart';
import 'convites.dart';
import 'cosmos.dart';
import 'missoes.dart';
import 'realidade.dart';

class MultiversoTela extends StatefulWidget {
  const MultiversoTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<MultiversoTela> createState() => _MultiversoTelaState();
}

class _MultiversoTelaState extends State<MultiversoTela> {
  int _aba = 0;
  late Future<Dados> _conta = widget.api.obter('api/app/conta');
  late Future<Dados> _vidas = widget.api.obter('api/vidas');

  void _recarregarConta() =>
      setState(() => _conta = widget.api.obter('api/app/conta'));
  void _recarregarVidas() =>
      setState(() => _vidas = widget.api.obter('api/vidas'));
  void _selecionar(int aba) {
    if (_aba == aba) return;
    setState(() => _aba = aba);
    if (aba != 0) _recarregarConta();
  }

  Future<void> _abrir(String vidaId, String usuarioId) async {
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => RealidadeTela(
          api: widget.api,
          vidaId: vidaId,
          usuarioId: usuarioId,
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

  Future<void> _criar(String usuarioId) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(builder: (_) => _NovaRealidade(api: widget.api)),
    );
    if (id == null || !mounted) return;
    _recarregarVidas();
    await _abrir(id, usuarioId);
  }

  @override
  Widget build(BuildContext context) {
    final conteudo = Leitura(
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
                    backgroundColor: const Color(0xFF080E1E),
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
                    total != null && usadas != null
                        ? '$usadas de $total vagas próprias ocupadas'
                        : '${vidas.length} $unidade',
                    style: const TextStyle(color: mutado),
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
                  FilledButton.icon(
                    onPressed: podeCriar ? () => _criar(usuarioId) : null,
                    icon: const Icon(Icons.add_rounded),
                    label: const Text('Nova realidade'),
                  ),
                ],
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
                        style: compacta
                            ? tema.headlineMedium
                            : tema.headlineLarge,
                      ),
                      const SizedBox(height: 12),
                      Text(
                        'Olá, $nome. Que realidade você quer explorar?',
                        style: tema.bodyLarge,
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
  const _Portal({required this.vida, required this.abrir});
  final Dados vida;
  final VoidCallback abrir;

  @override
  Widget build(BuildContext context) {
    final proprietaria = vida['souProprietario'] == true;
    final cor = proprietaria ? ciano : violeta;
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
              Container(
                width: 46,
                height: 46,
                decoration: BoxDecoration(
                  shape: BoxShape.circle,
                  color: cor.withValues(alpha: .09),
                  border: Border.all(color: cor.withValues(alpha: .45)),
                ),
                child: Icon(Icons.blur_circular_rounded, color: cor),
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
                      categoria is Dados
                          ? categoria['nome'] as String
                          : proprietaria
                          ? 'Minha realidade'
                          : 'Compartilhada',
                      style: const TextStyle(color: mutado),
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

class _NovaRealidade extends StatefulWidget {
  const _NovaRealidade({required this.api});
  final ParallelMeApi api;

  @override
  State<_NovaRealidade> createState() => _NovaRealidadeState();
}

class _NovaRealidadeState extends State<_NovaRealidade> {
  final _form = GlobalKey<FormState>();
  final _nome = TextEditingController();
  final _descricao = TextEditingController();
  late Future<List<Dados>> _categorias = widget.api.listar(
    'api/vidas/categorias',
  );
  String? _categoria;
  String? _erro;
  bool _ocupado = false;

  @override
  void dispose() {
    _nome.dispose();
    _descricao.dispose();
    super.dispose();
  }

  Future<void> _salvar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final dados = objeto(
        await widget.api.gravar('POST', 'api/vidas', {
          'nome': _nome.text.trim(),
          'descricao': _descricao.text.trim(),
          'categoriaVidaId': _categoria,
        }),
      );
      if (mounted) Navigator.of(context).pop(dados['vidaId'] as String);
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupado = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Nova realidade')),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 620,
        children: [
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 14),
          ],
          TextFormField(
            controller: _nome,
            maxLength: 120,
            enabled: !_ocupado,
            validator: obrigatorio,
            decoration: const InputDecoration(labelText: 'Nome da realidade'),
          ),
          const SizedBox(height: 12),
          TextFormField(
            controller: _descricao,
            maxLength: 1000,
            minLines: 3,
            maxLines: 6,
            enabled: !_ocupado,
            decoration: const InputDecoration(
              labelText: 'Descrição (opcional)',
            ),
          ),
          const SizedBox(height: 12),
          FutureBuilder(
            future: _categorias,
            builder: (context, estado) {
              if (estado.connectionState != ConnectionState.done)
                return const LinearProgressIndicator();
              if (!estado.hasData)
                return OutlinedButton.icon(
                  onPressed: () => setState(
                    () =>
                        _categorias = widget.api.listar('api/vidas/categorias'),
                  ),
                  icon: const Icon(Icons.refresh_rounded),
                  label: const Text('Recarregar categorias'),
                );
              return DropdownButtonFormField<String>(
                initialValue: _categoria ?? '',
                isExpanded: true,
                decoration: const InputDecoration(labelText: 'Categoria'),
                items: [
                  const DropdownMenuItem(
                    value: '',
                    child: Text('Sem categoria'),
                  ),
                  for (final categoria in estado.data!)
                    DropdownMenuItem(
                      value: categoria['categoriaVidaId'] as String,
                      child: Text(categoria['nome'] as String),
                    ),
                ],
                onChanged: _ocupado
                    ? null
                    : (valor) => _categoria = valor == '' ? null : valor,
              );
            },
          ),
          const SizedBox(height: 18),
          AcaoPrincipal('Criar realidade', acao: _salvar, ocupado: _ocupado),
        ],
      ),
    ),
  );
}
