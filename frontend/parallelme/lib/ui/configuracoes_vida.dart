import 'conversa_preferencias.dart';
import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'exclusoes_realidades.dart';
import 'decisoes_ui.dart';
import 'editor_vida.dart';

class ConfiguracoesVidaTela extends StatefulWidget {
  const ConfiguracoesVidaTela({
    super.key,
    required this.api,
    required this.vidaId,
  });
  final ParallelMeApi api;
  final String vidaId;

  @override
  State<ConfiguracoesVidaTela> createState() => _ConfiguracoesVidaTelaState();
}

class _ConfiguracoesVidaTelaState extends State<ConfiguracoesVidaTela> {
  String get _rota => 'api/vidas/${widget.vidaId}';
  late Future<Dados> _vida = widget.api.obter(_rota);
  bool _ocupado = false;
  String? _erro;

  void _carregar() => setState(() {
    _vida = widget.api.obter(_rota);
    _erro = null;
  });

  Future<void> _editar(Dados dados) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => EditorVidaTela(api: widget.api, vida: dados),
      ),
    );
    if (id != null && mounted) _carregar();
  }

  Future<void> _alterarAtivacao(Dados dados, bool ativar) async {
    if (_ocupado) return;
    final acao = ativar ? 'Reativar' : 'Inativar';
    final mensagem = ativar
        ? 'A realidade voltará a ocupar uma vaga própria. Os participantes ativos terão acesso novamente.'
        : 'A realidade ficará inacessível aos participantes e pedidos de transferência pendentes serão cancelados.';
    if (!await revisarAcao(
          context,
          titulo: '$acao realidade',
          item: dados['nome'] as String,
          efeito: mensagem,
          confirmar: acao,
          icone: ativar
              ? Icons.play_circle_outline
              : Icons.pause_circle_outline,
        ) ||
        !mounted ||
        _ocupado)
      return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final resposta = objeto(
        await widget.api.gravar(
          'POST',
          '$_rota/${ativar ? 'reativar' : 'inativar'}',
          {'versaoRegistro': dados['versaoRegistro']},
        ),
      );
      if (!mounted) return;
      setState(() => _vida = Future.value(resposta));
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            ativar ? 'Realidade reativada.' : 'Realidade inativada.',
          ),
        ),
      );
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _excluir(Dados dados) async {
    final enviada = await Navigator.of(context).push<Dados>(
      MaterialPageRoute(
        builder: (_) =>
            _EnviarLixeiraTela(api: widget.api, rota: _rota, vida: dados),
      ),
    );
    if (enviada == null || !mounted) return;
    final prazo = horarioFormatado(
      context,
      enviada['exclusaoDefinitivaPrevistaEm'] as String,
    );
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(
          'Realidade na lixeira. Recuperação disponível até $prazo, conforme a capacidade da conta.',
        ),
      ),
    );
    Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Configurações da realidade'),
      actions: [
        IconButton(
          tooltip: 'Atualizar configuração',
          onPressed: _ocupado ? null : _carregar,
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura(
      futuro: _vida,
      recarregar: _carregar,
      montar: (vida) {
        final ativa = vida['statusVida'] == 1;
        final autorizada = vida['souProprietario'] == true;
        final disponivel = autorizada && !_ocupado;
        return ColunaCentral(
          largura: 760,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Icon(
                    iconeVida(vida['icone']),
                    color: corVida(vida['cor']),
                    size: 38,
                  ),
                  const SizedBox(height: 12),
                  Text(
                    vida['nome'] as String,
                    style: Theme.of(context).textTheme.headlineMedium,
                  ),
                  const SizedBox(height: 8),
                  Chip(
                    label: Text(ativa ? 'Ativa' : 'Inativa'),
                    side: BorderSide(color: ativa ? ciano : ambarMissao),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 14),
            if (_ocupado) ...[
              const LinearProgressIndicator(),
              const SizedBox(height: 12),
            ],
            if (_erro != null) ...[
              Aviso(_erro!, erro: true),
              const SizedBox(height: 12),
            ],
            if (autorizada) ...[
              if (ativa)
                Padding(
                  padding: const EdgeInsets.only(bottom: 12),
                  child: Card(
                    child: ListTile(
                      leading: const Icon(Icons.edit_outlined, color: ciano),
                      title: const Text('Editar nome, descrição e aparência'),
                      subtitle: const Text('Categoria, cor e ícone'),
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: disponivel ? () => _editar(vida) : null,
                    ),
                  ),
                ),
              if (ativa)
                Card(
                  child: ListTile(
                    leading: const Icon(Icons.psychology_outlined, color: ciano),
                    title: const Text('Personalidade da IA nesta realidade'),
                    trailing: const Icon(Icons.chevron_right_rounded),
                    onTap: disponivel ? () => Navigator.of(context).push<void>(
                      MaterialPageRoute(builder: (_) => PersonalidadeIaTela.realidade(
                        api: widget.api, vidaId: widget.vidaId,
                      )),
                    ) : null,
                  ),
                ),
              Card(
                child: ListTile(
                  leading: Icon(
                    ativa
                        ? Icons.pause_circle_outline_rounded
                        : Icons.play_circle_outline_rounded,
                    color: ativa ? ambarMissao : verdeMissao,
                  ),
                  title: Text(
                    ativa ? 'Inativar realidade' : 'Reativar realidade',
                  ),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: disponivel
                      ? () => _alterarAtivacao(vida, !ativa)
                      : null,
                ),
              ),
              const SizedBox(height: 12),
              Card(
                child: ListTile(
                  leading: Icon(
                    Icons.delete_outline_rounded,
                    color: Theme.of(context).colorScheme.error,
                  ),
                  title: const Text('Enviar para a lixeira'),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: disponivel ? () => _excluir(vida) : null,
                ),
              ),
            ] else
              const Aviso(
                'A edição destas configurações é reservada ao proprietário.',
              ),
          ],
        );
      },
    ),
  );
}

class _EnviarLixeiraTela extends StatefulWidget {
  const _EnviarLixeiraTela({
    required this.api,
    required this.rota,
    required this.vida,
  });
  final ParallelMeApi api;
  final String rota;
  final Dados vida;

  @override
  State<_EnviarLixeiraTela> createState() => _EnviarLixeiraTelaState();
}

class _EnviarLixeiraTelaState extends State<_EnviarLixeiraTela> {
  final _form = GlobalKey<FormState>();
  final _confirmacao = TextEditingController();
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _confirmacao.dispose();
    super.dispose();
  }

  Future<void> _enviar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final resposta = objeto(
        await widget.api.gravar('POST', '${widget.rota}/solicitar-exclusao', {
          'nomeConfirmacao': _confirmacao.text,
          'versaoRegistro': widget.vida['versaoRegistro'],
        }),
      );
      if (mounted) Navigator.of(context).pop(resposta);
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupado = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) {
    final nome = widget.vida['nome'] as String;
    return Scaffold(
      appBar: AppBar(title: const Text('Enviar para a lixeira')),
      body: Form(
        key: _form,
        child: ColunaCentral(
          largura: 680,
          children: [
            Aviso(
              '“$nome” será retirada do Multiverso. A API informará na lixeira o prazo para recuperação.',
            ),
            const SizedBox(height: 14),
            TextFormField(
              controller: _confirmacao,
              enabled: !_ocupado,
              autocorrect: false,
              maxLength: 120,
              decoration: const InputDecoration(
                labelText: 'Digite o nome exato da realidade',
              ),
              validator: (valor) => valor == nome
                  ? null
                  : 'Confira o nome, incluindo maiúsculas e acentos.',
            ),
            const SizedBox(height: 14),
            if (_erro != null) ...[
              Aviso(_erro!, erro: true),
              const SizedBox(height: 10),
            ],
            AcaoPrincipal(
              'Confirmar envio para a lixeira',
              ocupado: _ocupado,
              acao: _enviar,
            ),
          ],
        ),
      ),
    );
  }
}

class LixeiraVidasTela extends StatefulWidget {
  const LixeiraVidasTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<LixeiraVidasTela> createState() => _LixeiraVidasTelaState();
}

class _LixeiraVidasTelaState extends State<LixeiraVidasTela> {
  late Future<Dados> _dados = _carregar();
  bool _ocupado = false;
  String? _erro;

  Future<Dados> _carregar() => widget.api.obter('api/vidas/lixeira');

  Future<void> _recuperar(Dados item) async {
    if (_ocupado ||
        !await revisarAcao(
          context,
          titulo: 'Recuperar realidade',
          item: item['nome'] as String,
          efeito: 'A realidade voltará ao Multiverso como ativa e usará uma vaga própria. '
              'A API verifica se a recuperação ainda está disponível.',
          confirmar: 'Recuperar realidade',
          icone: Icons.restore_rounded,
          dados: [
            if (item['solicitacaoExclusaoEm'] case final String data)
              ('Exclusão solicitada em', horarioFormatado(context, data)),
            if (item['exclusaoDefinitivaPrevistaEm'] case final String prazo)
              ('Prazo de recuperação', horarioFormatado(context, prazo)),
          ],
        ) ||
        !mounted ||
        _ocupado)
      return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('POST', 'api/vidas/${item['vidaId']}/recuperar', {
        'versaoRegistro': item['versaoRegistro'],
      });
      if (!mounted) return;
      setState(() => _dados = _carregar());
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(const SnackBar(content: Text('Realidade recuperada.')));
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Lixeira de realidades'),
      actions: [
        IconButton(
          tooltip: 'Comprovantes de exclusão',
          onPressed: () => Navigator.of(context).push<void>(
            MaterialPageRoute(
              builder: (_) => ComprovantesExclusaoTela(api: widget.api),
            ),
          ),
          icon: const Icon(Icons.receipt_long_outlined),
        ),
        IconButton(
          tooltip: 'Atualizar lixeira',
          onPressed: _ocupado
              ? null
              : () => setState(() {
                  _dados = _carregar();
                  _erro = null;
                }),
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (dados) {
        final vidas = lista(dados['vidas']);
        return ColunaCentral(
          largura: 820,
          children: [
            if (_erro != null) ...[
              Aviso(_erro!, erro: true),
              const SizedBox(height: 12),
            ],
            if (vidas.isEmpty) const Aviso('Nenhuma realidade na lixeira.'),
            for (final item in vidas)
              Padding(
                padding: const EdgeInsets.only(bottom: 12),
                child: PainelCosmos(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Icon(
                        iconeVida(item['icone']),
                        color: corVida(item['cor']),
                        size: 32,
                      ),
                      const SizedBox(height: 8),
                      Text(
                        item['nome'] as String,
                        style: Theme.of(context).textTheme.titleLarge,
                      ),
                      const SizedBox(height: 8),
                      Text(
                        item['prazoExpirado'] == true
                            ? 'Prazo de recuperação encerrado'
                            : 'Recuperável até ${horarioFormatado(context, item['exclusaoDefinitivaPrevistaEm'] as String)}',
                      ),
                      TextButton.icon(
                        onPressed: _ocupado
                            ? null
                            : () => Navigator.of(context).push<void>(
                                MaterialPageRoute(
                                  builder: (_) => SituacaoExclusaoTela(
                                    api: widget.api,
                                    id: item['vidaId'] as String,
                                    nome: item['nome'] as String,
                                  ),
                                ),
                              ),
                        icon: const Icon(Icons.history_rounded),
                        label: const Text('Acompanhar exclusão'),
                      ),
                      if (item['prazoExpirado'] != true) ...[
                        const SizedBox(height: 12),
                        OutlinedButton.icon(
                          onPressed: _ocupado ? null : () => _recuperar(item),
                          icon: const Icon(Icons.restore_rounded),
                          label: const Text('Recuperar realidade'),
                        ),
                      ],
                    ],
                  ),
                ),
              ),
          ],
        );
      },
    ),
  );
}
