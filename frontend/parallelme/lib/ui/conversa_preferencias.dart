import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

class ResumoConversaTela extends StatefulWidget {
  const ResumoConversaTela({super.key, required this.api, required this.rota});
  final ParallelMeApi api;
  final String rota;

  @override
  State<ResumoConversaTela> createState() => _ResumoConversaTelaState();
}

class _ResumoConversaTelaState extends State<ResumoConversaTela> {
  late Future<Dados> _resumo = widget.api.obter(widget.rota);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Resumo da conversa')),
    body: Leitura(
      futuro: _resumo,
      recarregar: () => setState(() => _resumo = widget.api.obter(widget.rota)),
      montar: (dados) {
        final trechos = lista(dados['trechos']);
        return ColunaCentral(
          largura: 760,
          children: [
            if (trechos.isEmpty)
              const Aviso('Ainda não há mensagens para resumir.')
            else ...[
              Text(
                'Trechos de ${dados['mensagensAnalisadas']} mensagens recentes',
                style: Theme.of(context).textTheme.titleLarge,
              ),
              const SizedBox(height: 12),
              if (dados['temMensagensAnteriores'] == true) ...[
                Text(
                  'As mensagens anteriores permanecem no histórico.',
                  style: TextStyle(
                    color: Theme.of(context).colorScheme.onSurfaceVariant,
                  ),
                ),
                const SizedBox(height: 12),
              ],
              for (final trecho in trechos)
                Padding(
                  padding: const EdgeInsets.only(bottom: 10),
                  child: PainelCosmos(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          trecho['papel'] == 3 ? 'Eu paralelo' : 'Pessoa',
                          style: TextStyle(
                            color: Theme.of(context).colorScheme.primary,
                          ),
                        ),
                        const SizedBox(height: 7),
                        SelectableText(trecho['conteudo'] as String),
                      ],
                    ),
                  ),
                ),
            ],
          ],
        );
      },
    ),
  );
}

enum _EscopoPersonalidade {
  conta(2, 'Personalidade da conta', 'Padrão do sistema', 'para esta conta'),
  realidade(3, 'Personalidade da realidade', 'Preferência da conta', 'para esta realidade'),
  conversa(4, 'Personalidade da conversa', 'Preferência da realidade', 'para esta conversa');

  const _EscopoPersonalidade(this.codigo, this.titulo, this.padrao, this.destino);

  final int codigo;
  final String titulo;
  final String padrao;
  final String destino;
}

class PersonalidadeIaTela extends StatefulWidget {
  const PersonalidadeIaTela.conversa({
    super.key,
    required this.api,
    required this.rota,
  }) : _escopo = _EscopoPersonalidade.conversa;

  const PersonalidadeIaTela.conta({super.key, required this.api})
    : rota = 'api/ia/personalidades/preferencia',
      _escopo = _EscopoPersonalidade.conta;

  PersonalidadeIaTela.realidade({
    super.key,
    required this.api,
    required String vidaId,
  }) : rota = 'api/vidas/${Uri.encodeComponent(vidaId)}/personalidade',
       _escopo = _EscopoPersonalidade.realidade;
  final ParallelMeApi api;
  final String rota;
  final _EscopoPersonalidade _escopo;

  @override
  State<PersonalidadeIaTela> createState() =>
      _PersonalidadeIaTelaState();
}

class _PersonalidadeIaTelaState extends State<PersonalidadeIaTela> {
  final _form = GlobalKey<FormState>();
  final _estilo = TextEditingController();
  late Future<(List<Dados>, Dados?)> _dados = _carregar();
  String? _id;
  bool _selecionou = false;
  bool _salvando = false;
  String? _erro;

  Future<(List<Dados>, Dados?)> _carregar() async {
    final dados = await Future.wait<Object?>([
      widget.api.listar('api/ia/personalidades'),
      widget.api.consultar(widget.rota),
    ]);
    final efetiva = dados[1] == null ? null : objeto(dados[1]);
    if (mounted)
      _estilo.text = efetiva?['estiloPersonalizado'] as String? ?? '';
    return (dados[0] as List<Dados>, efetiva);
  }

  @override
  void dispose() {
    _estilo.dispose();
    super.dispose();
  }

  Future<void> _salvar(
    String? id,
    bool personalizada, {
    bool herdar = false,
    String? nome,
  }) async {
    if (_salvando ||
        (!herdar && (id == null || !_form.currentState!.validate())))
      return;
    final estilo = _estilo.text.trim();
    final escopo = widget._escopo;
    final acao = herdar ? 'Restaurar herança' : 'Aplicar personalidade';
    final confirmou = await revisarAcao(
      context,
      titulo: escopo.titulo,
      item: herdar
          ? escopo.padrao
          : nome ?? 'Personalidade selecionada',
      efeito: herdar
          ? 'A preferência deste nível será removida. O app voltará a resolver a personalidade pela hierarquia.'
          : 'A escolha será usada nas próximas respostas ${escopo.destino} quando não houver uma preferência mais específica.',
      confirmar: acao,
      icone: Icons.psychology_outlined,
      dados: [if (personalizada && !herdar) ('Instruções de estilo', estilo)],
    );
    if (!confirmou || !mounted || _salvando) return;
    setState(() {
      _salvando = true;
      _erro = null;
    });
    try {
      if (herdar) {
        await widget.api.excluir(widget.rota);
      } else {
        await widget.api.gravar('PUT', widget.rota, {
          'personalidadeId': id,
          if (personalizada) 'estiloPersonalizado': estilo,
        });
      }
      if (mounted) Navigator.of(context).pop();
    } catch (erro) {
      if (mounted)
        setState(() {
          _salvando = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(widget._escopo.titulo)),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (dados) {
        final (opcoes, efetiva) = dados;
        final idEfetivo = efetiva?['personalidadeId'] as String?;
        final escolha = _selecionou
            ? _id
            : (opcoes.any((p) => p['personalidadeId'] == idEfetivo)
                  ? idEfetivo
                  : null);
        final item = opcoes.where((p) => p['personalidadeId'] == escolha);
        final personalizada =
            item.isNotEmpty && item.first['codigo'] == 'PERSONALIZADA';
        final descricao = item.isEmpty
            ? null
            : item.first['descricao'] as String?;
        final escopo = switch (efetiva?['escopo']) {
          4 => 'Desta conversa',
          3 => 'Da realidade',
          2 => 'Da conta',
          _ => 'Padrão do sistema',
        };
        return Form(
          key: _form,
          child: ColunaCentral(
            largura: 680,
            children: [
              if (efetiva != null) ...[
                Aviso('Em uso: ${efetiva['nome']} · $escopo'),
                const SizedBox(height: 12),
              ],
              if (opcoes.isEmpty)
                const Aviso('Nenhuma personalidade disponível.')
              else ...[
                DropdownButtonFormField<String>(
                  initialValue: escolha,
                  isExpanded: true,
                  decoration: const InputDecoration(
                    labelText: 'Personalidade',
                  ),
                  items: [
                    for (final item in opcoes)
                      DropdownMenuItem(
                        value: item['personalidadeId'] as String,
                        child: Text(item['nome'] as String),
                      ),
                  ],
                  onChanged: _salvando
                      ? null
                      : (valor) => setState(() {
                          _selecionou = true;
                          _id = valor;
                        }),
                ),
                if (descricao != null) ...[
                  const SizedBox(height: 8),
                  Text(
                    descricao,
                    style: TextStyle(
                      color: Theme.of(context).colorScheme.onSurfaceVariant,
                    ),
                  ),
                ],
                if (personalizada) ...[
                  const SizedBox(height: 14),
                  TextFormField(
                    controller: _estilo,
                    maxLength: 1000,
                    minLines: 3,
                    maxLines: 7,
                    enabled: !_salvando,
                    validator: obrigatorio,
                    decoration: const InputDecoration(
                      labelText: 'Estilo de resposta',
                    ),
                  ),
                ],
                const SizedBox(height: 14),
                AcaoPrincipal(
                  'Salvar ${widget._escopo.destino}',
                  ocupado: _salvando,
                  acao: escolha == null
                      ? null
                      : () => _salvar(
                          escolha,
                          personalizada,
                          nome: item.isEmpty
                              ? null
                              : item.first['nome'] as String?,
                        ),
                ),
              ],
              if (efetiva?['escopo'] == widget._escopo.codigo) ...[
                const SizedBox(height: 8),
                OutlinedButton(
                  onPressed: _salvando
                      ? null
                      : () => _salvar(null, false, herdar: true),
                  child: const Text('Voltar à personalidade herdada'),
                ),
              ],
              if (_erro != null) ...[
                const SizedBox(height: 12),
                Aviso(_erro!, erro: true),
              ],
            ],
          ),
        );
      },
    ),
  );
}
