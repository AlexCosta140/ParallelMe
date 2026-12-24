import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import '../api/uuid.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

const _estilos = {
  'ILUSTRACAO': 'Ilustração',
  'AQUARELA': 'Aquarela',
  'QUADRINHOS': 'Quadrinhos',
};

String _rotuloEstado(Object? estado) => switch (estado) {
  'PROCESSANDO' => 'Em processamento',
  'DISPONIVEL' => 'Disponível',
  'FALHOU' => 'Geração falhou',
  _ => 'Indisponível',
};

String _validade(BuildContext context, Dados avatar) {
  final valor = avatar['expiraEm'] as String;
  final data = DateTime.parse(valor);
  final utc = data.isUtc
      ? data
      : DateTime.utc(
          data.year,
          data.month,
          data.day,
          data.hour,
          data.minute,
          data.second,
        );
  return 'Expira em ${horarioFormatado(context, utc.toIso8601String())}';
}

class AvataresPrivadosTela extends StatefulWidget {
  const AvataresPrivadosTela({
    super.key,
    required this.api,
    required this.rotaVida,
    required this.edita,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final bool edita;

  @override
  State<AvataresPrivadosTela> createState() => _AvataresPrivadosTelaState();
}

class _AvataresPrivadosTelaState extends State<AvataresPrivadosTela> {
  String get _rota => '${widget.rotaVida}/avatares';
  int _versao = 0;

  Future<void> _abrir(Dados avatar) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _DetalheAvatar(
          api: widget.api,
          rota: '$_rota/${avatar['operacaoId']}',
          avatar: avatar,
        ),
      ),
    );
    if (mounted) setState(() => _versao++);
  }

  Future<void> _criar() async {
    final avatar = await Navigator.of(context).push<Dados>(
      MaterialPageRoute(
        builder: (_) => _CriarAvatar(api: widget.api, rota: _rota),
      ),
    );
    if (!mounted) return;
    if (avatar == null) {
      setState(() => _versao++);
      return;
    }
    await _abrir(avatar);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Avatares privados'),
      actions: [
        IconButton(
          tooltip: 'Atualizar galeria',
          onPressed: () => setState(() => _versao++),
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: ListaPaginada(
      api: widget.api,
      rota: _rota,
      versao: _versao,
      tamanhoPagina: 25,
      vazia: 'Você ainda não tem avatares nesta realidade.',
      cabecalho: [
        const Aviso('Somente você pode ver seus avatares.'),
        if (widget.edita)
          Padding(
            padding: const EdgeInsets.only(top: 12, bottom: 12),
            child: Align(
              alignment: Alignment.centerLeft,
              child: FilledButton.icon(
                onPressed: _criar,
                icon: const Icon(Icons.add_rounded),
                label: const Text('Novo avatar'),
              ),
            ),
          ),
      ],
      montar: (itens) => Column(
        children: [
          for (final avatar in itens)
            Card(
              child: ListTile(
                leading: const Icon(Icons.face_outlined, color: ciano),
                title: Text(_estilos[avatar['estilo']] ?? 'Avatar'),
                subtitle: Text(_rotuloEstado(avatar['estado'])),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrir(avatar),
              ),
            ),
        ],
      ),
    ),
  );
}

class _CriarAvatar extends StatefulWidget {
  const _CriarAvatar({required this.api, required this.rota});

  final ParallelMeApi api;
  final String rota;

  @override
  State<_CriarAvatar> createState() => _CriarAvatarState();
}

class _CriarAvatarState extends State<_CriarAvatar> {
  late Future<Dados> _opcoes = _carregar();
  final _operacoes = <String, String>{};
  String? _estilo;
  bool _consentiu = false;
  bool _ocupado = false;
  String? _erro;

  Future<Dados> _carregar() => widget.api.obter('${widget.rota}/opcoes');

  Future<void> _gerar(String estilo) async {
    if (_ocupado || !_consentiu) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar geração de avatar',
      item: 'Avatar privado',
      efeito: 'A geração usará a foto do seu perfil e seguirá os limites da sua conta.',
      confirmar: 'Gerar avatar',
      icone: Icons.face_retouching_natural,
    );
    if (!confirmou || !mounted || _ocupado || !_consentiu) return;
    final operacao = _operacoes.putIfAbsent(estilo, novoUuid);
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final avatar = objeto(
        await widget.api.gravar('POST', widget.rota, {
          'operacaoId': operacao,
          'estilo': estilo,
          'autorizaUsoDaFoto': true,
        }, limite: const Duration(seconds: 125)),
      );
      if (mounted) Navigator.pop(context, avatar);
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
      appBar: AppBar(title: const Text('Criar avatar privado')),
      body: Leitura(
        futuro: _opcoes,
        recarregar: () => setState(() => _opcoes = _carregar()),
        montar: (opcoes) {
          final creditos = opcoes['creditosPorGeracao'] as int?;
          final temFoto = opcoes['temFoto'] == true;
          final disponivel = opcoes['disponivel'] == true && creditos != null;
          final estilos = (opcoes['estilos'] as List)
              .where(_estilos.containsKey)
              .cast<String>()
              .toList();
          final estilo = estilos.contains(_estilo)
              ? _estilo
              : estilos.firstOrNull;
          return ColunaCentral(
            largura: 680,
            children: [
              if (!disponivel)
                const Aviso(
                  'A geração de avatares está indisponível para esta conta.',
                )
              else
                Aviso('A geração usa $creditos créditos de IA.'),
              if (!temFoto)
                const Padding(
                  padding: EdgeInsets.only(top: 12),
                  child: Aviso(
                    'Adicione uma foto em Minha conta → Foto de perfil.',
                  ),
                ),
              if (disponivel && temFoto && estilo != null) ...[
                const SizedBox(height: 16),
                DropdownButtonFormField<String>(
                  initialValue: estilo,
                  isExpanded: true,
                  decoration: const InputDecoration(
                    labelText: 'Estilo do avatar',
                  ),
                  items: [
                    for (final codigo in estilos)
                      DropdownMenuItem(
                        value: codigo,
                        child: Text(_estilos[codigo]!),
                      ),
                  ],
                  onChanged: _ocupado
                      ? null
                      : (valor) => setState(() => _estilo = valor),
                ),
                const SizedBox(height: 12),
                CheckboxListTile(
                  contentPadding: EdgeInsets.zero,
                  value: _consentiu,
                  title: const Text(
                    'Autorizo o envio da minha foto de perfil ao provedor de IA para gerar este avatar.',
                  ),
                  onChanged: _ocupado
                      ? null
                      : (valor) => setState(() => _consentiu = valor == true),
                ),
                if (_erro case final String erro) Aviso(erro, erro: true),
                const SizedBox(height: 12),
                AcaoPrincipal(
                  'Gerar avatar',
                  ocupado: _ocupado,
                  acao: _consentiu ? () => _gerar(estilo) : null,
                ),
              ],
            ],
          );
        },
      ),
    ),
  );
}

class _DetalheAvatar extends StatefulWidget {
  const _DetalheAvatar({
    required this.api,
    required this.rota,
    required this.avatar,
  });

  final ParallelMeApi api;
  final String rota;
  final Dados avatar;

  @override
  State<_DetalheAvatar> createState() => _DetalheAvatarState();
}

class _DetalheAvatarState extends State<_DetalheAvatar> {
  late var _dados = widget.api.obterAvatarPrivado(widget.rota);
  bool _descartando = false;
  String? _erro;

  void _atualizar() =>
      setState(() => _dados = widget.api.obterAvatarPrivado(widget.rota));

  Future<void> _descartar() async {
    if (_descartando) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Descartar avatar',
      item: 'Avatar selecionado',
      efeito: 'O avatar sairá da sua galeria privada.',
      confirmar: 'Descartar avatar',
      icone: Icons.person_remove_outlined,
    );
    if (!mounted || !confirmou || _descartando) return;
    setState(() {
      _descartando = true;
      _erro = null;
    });
    try {
      await widget.api.excluir(widget.rota);
      if (mounted) Navigator.pop(context);
    } on ApiFalha catch (erro) {
      if (!mounted) return;
      if (erro.status == 404) {
        Navigator.pop(context);
      } else {
        setState(() => _erro = erroVisivel(erro));
      }
    } finally {
      if (mounted) setState(() => _descartando = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Avatar privado'),
      actions: [
        IconButton(
          tooltip: 'Atualizar avatar',
          onPressed: _descartando ? null : _atualizar,
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        final avatar = dados.estado ?? widget.avatar;
        final imagem = dados.imagem;
        return ColunaCentral(
          largura: 620,
          children: [
            Text(
              _estilos[avatar['estilo']] ?? 'Avatar',
              style: Theme.of(context).textTheme.headlineSmall,
            ),
            if (imagem != null) ...[
              const SizedBox(height: 16),
              ClipRRect(
                borderRadius: BorderRadius.circular(18),
                child: Image.memory(
                  imagem,
                  semanticLabel: 'Imagem do seu avatar privado',
                  fit: BoxFit.contain,
                  errorBuilder: (context, erro, pilha) => const Aviso(
                    'Não foi possível exibir a imagem.',
                    erro: true,
                  ),
                ),
              ),
            ] else ...[
              const SizedBox(height: 12),
              Aviso(_rotuloEstado(avatar['estado'])),
            ],
            const SizedBox(height: 12),
            Text(_validade(context, avatar)),
            if (_erro case final String erro) Aviso(erro, erro: true),
            const SizedBox(height: 12),
            Align(
              alignment: Alignment.centerLeft,
              child: OutlinedButton.icon(
                onPressed: _descartando ? null : _descartar,
                icon: const Icon(Icons.delete_outline_rounded),
                label: const Text('Descartar avatar'),
              ),
            ),
          ],
        );
      },
    ),
  );
}
