import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'anexos_chamado.dart';
import 'cosmos.dart';
import 'finalizacao_fluxo.dart';
import 'decisoes_ui.dart';
import 'funcionalidades_usuario.dart';
import 'status_servico.dart';

part 'assistente_ajuda.dart';

const _suporte = 'api/suporte';

Future<T?> _abrir<T>(BuildContext context, Widget tela) =>
    Navigator.of(context).push<T>(MaterialPageRoute(builder: (_) => tela));

class AjudaTela extends StatefulWidget {
  const AjudaTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<AjudaTela> createState() => _AjudaTelaState();
}

class _AjudaTelaState extends State<AjudaTela> {
  final _form = GlobalKey<FormState>();
  final _busca = TextEditingController();
  int _versao = 0;
  int? _categoria;
  String _termo = '';
  late Future<List<Dados>> _categorias = widget.api.listar(
    '$_suporte/categorias',
  );

  @override
  void dispose() {
    _busca.dispose();
    super.dispose();
  }

  void _pesquisar() {
    if (!_form.currentState!.validate()) return;
    FocusScope.of(context).unfocus();
    setState(() {
      _termo = _busca.text.trim();
      _versao++;
    });
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Central de Ajuda'),
      actions: [
        IconButton(
          tooltip: 'Status do serviço',
          icon: const Icon(Icons.monitor_heart_outlined),
          onPressed: () =>
              _abrir<void>(context, StatusServicoTela(api: widget.api)),
        ),
      ],
    ),
    body: ListaPaginada(
      api: widget.api,
      versao: _versao,
      rota:
          Uri.parse(
                '$_suporte/${_termo.isEmpty ? 'artigos' : 'pesquisa-artigos'}',
              )
              .replace(
                queryParameters: {
                  if (_termo.isNotEmpty) 'termo': _termo,
                  if (_categoria != null) 'categoria': '$_categoria',
                },
              )
              .toString(),
      vazia: 'Nenhum artigo encontrado.',
      cabecalho: [
        PainelCosmos(
          child: Form(
            key: _form,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text(
                  'Artigos e atendimento',
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                const SizedBox(height: 12),
                TextFormField(
                  controller: _busca,
                  maxLength: 120,
                  textInputAction: TextInputAction.search,
                  decoration: const InputDecoration(
                    labelText: 'Buscar artigos',
                    prefixIcon: Icon(Icons.search_rounded),
                  ),
                  onFieldSubmitted: (_) => _pesquisar(),
                  validator: (valor) {
                    final tamanho = valor?.trim().length ?? 0;
                    return tamanho > 0 && tamanho < 3
                        ? 'Informe pelo menos três caracteres.'
                        : null;
                  },
                ),
                FutureBuilder<List<Dados>>(
                  future: _categorias,
                  builder: (context, estado) {
                    if (estado.hasError)
                      return TextButton(
                        onPressed: () => setState(
                          () => _categorias = widget.api.listar(
                            '$_suporte/categorias',
                          ),
                        ),
                        child: const Text('Recarregar categorias'),
                      );
                    if (!estado.hasData) return const LinearProgressIndicator();
                    return _Categorias(
                      itens: estado.data!,
                      valor: _categoria,
                      todas: true,
                      alterar: (id) => setState(() => _categoria = id),
                    );
                  },
                ),
                const SizedBox(height: 12),
                Wrap(
                  spacing: 10,
                  runSpacing: 8,
                  children: [
                    OutlinedButton.icon(
                      onPressed: () => _abrir<void>(
                        context,
                        _PerguntaAjudaTela(api: widget.api),
                      ),
                      icon: const Icon(Icons.question_answer_outlined),
                      label: const Text('Assistente de ajuda'),
                    ),
                    FilledButton(
                      onPressed: _pesquisar,
                      child: const Text('Pesquisar'),
                    ),
                    OutlinedButton.icon(
                      onPressed: () => _abrir<void>(
                        context,
                        _CategoriasAjudaTela(api: widget.api),
                      ),
                      icon: const Icon(Icons.folder_open_rounded),
                      label: const Text('Explorar por assunto'),
                    ),
                    OutlinedButton.icon(
                      onPressed: () =>
                          _abrir<void>(context, _ChamadosTela(api: widget.api)),
                      icon: const Icon(Icons.support_agent_rounded),
                      label: const Text('Meus chamados'),
                    ),
                  ],
                ),
              ],
            ),
          ),
        ),
        const SizedBox(height: 16),
      ],
      montar: (itens) =>
          _lista(itens, (item) => _entradaArtigo(context, widget.api, item)),
    ),
  );
}

Widget _entradaArtigo(BuildContext context, ParallelMeApi api, Dados item) =>
    ListTile(
      leading: const Icon(Icons.article_outlined),
      title: Text(item['titulo'] as String),
      subtitle: switch (item['resumo']) {
        final String resumo when resumo.isNotEmpty => Text(resumo),
        _ => null,
      },
      trailing: const Icon(Icons.chevron_right_rounded),
      onTap: () => _abrir<void>(
        context,
        _ArtigoTela(api: api, slug: item['slug'] as String),
      ),
    );

class _CategoriasAjudaTela extends StatefulWidget {
  const _CategoriasAjudaTela({required this.api});
  final ParallelMeApi api;

  @override
  State<_CategoriasAjudaTela> createState() => _CategoriasAjudaTelaState();
}

class _CategoriasAjudaTelaState extends State<_CategoriasAjudaTela> {
  late Future<List<Dados>> _dados = _carregar();
  Future<List<Dados>> _carregar() => widget.api.listar('$_suporte/categorias');

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Assuntos da Central de Ajuda')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (categorias) => ColunaCentral(
        largura: 760,
        children: [
          if (categorias.isEmpty)
            const Aviso('Nenhum assunto disponível no momento.'),
          _lista(
            categorias,
            (categoria) => ListTile(
              leading: const Icon(Icons.folder_outlined),
              title: Text(categoria['nome'] as String),
              subtitle: switch (categoria['descricao']) {
                final String texto when texto.isNotEmpty => Text(texto),
                _ => null,
              },
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => _abrir<void>(
                context,
                _ArtigosAssuntoTela(api: widget.api, categoria: categoria),
              ),
            ),
          ),
        ],
      ),
    ),
  );
}

class _ArtigosAssuntoTela extends StatelessWidget {
  const _ArtigosAssuntoTela({required this.api, required this.categoria});

  final ParallelMeApi api;
  final Dados categoria;

  @override
  Widget build(BuildContext context) {
    final nome = categoria['nome'] as String;
    final descricao = categoria['descricao'];
    return Scaffold(
      appBar: AppBar(title: Text(nome)),
      body: ListaPaginada(
        api: api,
        rota: '$_suporte/artigos?categoria=${categoria['categoriaSuporteId']}',
        vazia: 'Ainda não há artigos publicados neste assunto.',
        cabecalho: [
          if (descricao is String && descricao.isNotEmpty) ...[
            PainelCosmos(child: Text(descricao)),
            const SizedBox(height: 14),
          ],
        ],
        montar: (itens) =>
            _lista(itens, (item) => _entradaArtigo(context, api, item)),
      ),
    );
  }
}

Widget _lista(List<Dados> itens, Widget Function(Dados) montar) => Column(
  crossAxisAlignment: CrossAxisAlignment.stretch,
  children: [
    for (final item in itens)
      Padding(
        padding: const EdgeInsets.only(bottom: 10),
        child: Card(child: montar(item)),
      ),
  ],
);

class _ArtigoTela extends StatefulWidget {
  const _ArtigoTela({required this.api, required this.slug});
  final ParallelMeApi api;
  final String slug;

  @override
  State<_ArtigoTela> createState() => _ArtigoTelaState();
}

class _ArtigoTelaState extends State<_ArtigoTela> {
  late Future<Dados> _dados = _carregar();
  Future<Dados> _carregar() =>
      widget.api.obter('$_suporte/artigos/${Uri.encodeComponent(widget.slug)}');

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Artigo de ajuda')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (dados) => ColunaCentral(
        largura: 760,
        children: [
          Text(
            dados['titulo'] as String,
            style: Theme.of(context).textTheme.headlineMedium,
          ),
          const SizedBox(height: 16),
          PainelCosmos(child: SelectableText(dados['conteudo'] as String)),
          const SizedBox(height: 12),
          OutlinedButton.icon(
            onPressed: () => Navigator.of(context).push<void>(
              MaterialPageRoute(
                builder: (_) =>
                    _ArtigosRelacionados(api: widget.api, slug: widget.slug),
              ),
            ),
            icon: const Icon(Icons.auto_stories_outlined),
            label: const Text('Artigos relacionados'),
          ),
          const SizedBox(height: 8),
          TextButton.icon(
            onPressed: () async {
              final id = await _abrir<String>(
                context,
                _FormularioChamado(api: widget.api),
              );
              if (id != null && context.mounted) {
                await _abrir<void>(
                  context,
                  _ChamadoTela(api: widget.api, id: id),
                );
              }
            },
            icon: const Icon(Icons.support_agent_rounded),
            label: const Text('Ainda preciso de ajuda'),
          ),
        ],
      ),
    ),
  );
}

class _ArtigosRelacionados extends StatefulWidget {
  const _ArtigosRelacionados({required this.api, required this.slug});
  final ParallelMeApi api;
  final String slug;

  @override
  State<_ArtigosRelacionados> createState() => _ArtigosRelacionadosState();
}

class _ArtigosRelacionadosState extends State<_ArtigosRelacionados> {
  late Future<List<Dados>> _artigos = _carregar();

  Future<List<Dados>> _carregar() => widget.api.listar(
    '$_suporte/artigos/${Uri.encodeComponent(widget.slug)}/relacionados',
  );

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Artigos relacionados')),
    body: Leitura(
      futuro: _artigos,
      recarregar: () => setState(() => _artigos = _carregar()),
      montar: (artigos) => ColunaCentral(
        largura: 760,
        children: [
          if (artigos.isEmpty)
            const Aviso('Nenhum outro artigo publicado nesta categoria.'),
          _lista(
            artigos,
            (artigo) => _entradaArtigo(context, widget.api, artigo),
          ),
        ],
      ),
    ),
  );
}

class _ChamadosTela extends StatefulWidget {
  const _ChamadosTela({required this.api});
  final ParallelMeApi api;

  @override
  State<_ChamadosTela> createState() => _ChamadosTelaState();
}

class _ChamadosTelaState extends State<_ChamadosTela> {
  int _versao = 0;

  Future<void> _detalhes(String id) async {
    await _abrir<void>(context, _ChamadoTela(api: widget.api, id: id));
    if (mounted) setState(() => _versao++);
  }

  Future<void> _novo() async {
    final id = await _abrir<String>(
      context,
      _FormularioChamado(api: widget.api),
    );
    if (id != null && mounted) await _detalhes(id);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Meus chamados')),
    body: ListaPaginada(
      api: widget.api,
      rota: '$_suporte/chamados',
      versao: _versao,
      vazia: 'Você ainda não abriu chamados.',
      cabecalho: [
        Align(
          alignment: Alignment.centerLeft,
          child: FilledButton.icon(
            onPressed: _novo,
            icon: const Icon(Icons.add_rounded),
            label: const Text('Abrir chamado'),
          ),
        ),
        const SizedBox(height: 14),
      ],
      montar: (itens) => _lista(
        itens,
        (item) => ListTile(
          leading: const Icon(Icons.support_agent_rounded),
          title: Text(item['assunto'] as String),
          subtitle: Text(
            'Protocolo ${item['numeroProtocolo']} · ${_status(item['status'])}',
          ),
          onTap: () => _detalhes(item['chamadoId'] as String),
        ),
      ),
    ),
  );
}

String _status(Object? valor) =>
    (valor as String? ?? 'Indisponível').replaceAll('_', ' ').toLowerCase();

class _ChamadoTela extends StatefulWidget {
  const _ChamadoTela({required this.api, required this.id});
  final ParallelMeApi api;
  final String id;

  @override
  State<_ChamadoTela> createState() => _ChamadoTelaState();
}

class _ChamadoTelaState extends State<_ChamadoTela> {
  String get _rota => '$_suporte/chamados/${widget.id}';
  late Future<Dados> _dados = widget.api.obter(_rota);
  int _versao = 0;

  void _atualizar() => setState(() {
    _dados = widget.api.obter(_rota);
    _versao++;
  });

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Detalhes do chamado'),
      actions: [
        IconButton(
          onPressed: _atualizar,
          tooltip: 'Atualizar',
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (item) => ListaPaginada(
        api: widget.api,
        rota: '$_rota/mensagens',
        versao: _versao,
        vazia: 'Nenhuma mensagem registrada.',
        cabecalho: [
          AtalhosChamadoUsuario(
            api: widget.api,
            rota: _rota,
            assunto: item['assunto'] as String,
            status: item['status'] as String?,
          ),
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  item['assunto'] as String,
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                Text(
                  'Protocolo ${item['numeroProtocolo']} · ${_status(item['status'])}',
                ),
                const SizedBox(height: 10),
                SelectableText(item['descricaoInicial'] as String),
                const SizedBox(height: 10),
                OutlinedButton(
                  onPressed:
                      !const {
                        'ABERTO',
                        'EM_ATENDIMENTO',
                        'AGUARDANDO_USUARIO',
                      }.contains(item['status'])
                      ? null
                      : () async {
                          final enviou = await _abrir<String>(
                            context,
                            _FormularioChamado(
                              api: widget.api,
                              rotaResposta: '$_rota/mensagens',
                            ),
                          );
                          if (enviou != null && mounted) _atualizar();
                        },
                  child: const Text('Responder'),
                ),
              ],
            ),
          ),
          const SizedBox(height: 16),
        ],
        montar: (itens) => _lista(
          itens,
          (mensagem) => ListTile(
            title: Text(
              '${_status(mensagem['tipoAutor'])} · ${horarioFormatado(context, mensagem['dataCriacao'] as String)}',
            ),
            subtitle: Text(
              mensagem['mensagem'] as String,
              maxLines: 4,
              overflow: TextOverflow.ellipsis,
            ),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => _abrir<void>(
              context,
              _MensagemChamadoTela(
                api: widget.api,
                rota: _rota,
                chamado: item,
                mensagem: mensagem,
              ),
            ),
          ),
        ),
      ),
    ),
  );
}

class _MensagemChamadoTela extends StatelessWidget {
  const _MensagemChamadoTela({
    required this.api,
    required this.rota,
    required this.chamado,
    required this.mensagem,
  });

  final ParallelMeApi api;
  final String rota;
  final Dados chamado;
  final Dados mensagem;

  @override
  Widget build(BuildContext context) {
    final id = mensagem['mensagemChamadoId'];
    final permiteAnexo =
        const {
          'ABERTO',
          'EM_ATENDIMENTO',
          'AGUARDANDO_USUARIO',
        }.contains(chamado['status']) &&
        mensagem['tipoAutor'] == 'USUARIO';
    return Scaffold(
      appBar: AppBar(title: const Text('Mensagem do chamado')),
      body: ColunaCentral(
        largura: 760,
        children: [
          Text(
            chamado['assunto'] as String,
            style: Theme.of(context).textTheme.headlineSmall,
          ),
          Text('Protocolo ${chamado['numeroProtocolo']}'),
          const SizedBox(height: 14),
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  mensagem['tipoAutor'] == 'USUARIO'
                      ? 'Você'
                      : _status(mensagem['tipoAutor']),
                  style: Theme.of(context).textTheme.titleMedium,
                ),
                Text(
                  horarioFormatado(context, mensagem['dataCriacao'] as String),
                ),
                const Divider(height: 26),
                SelectableText(mensagem['mensagem'] as String),
              ],
            ),
          ),
          const SizedBox(height: 14),
          Wrap(
            spacing: 10,
            runSpacing: 10,
            children: [
              if (id is String)
                FilledButton.tonalIcon(
                  onPressed: () => _abrir<void>(
                    context,
                    AnexosChamadoTela(
                      api: api,
                      rotaChamado: rota,
                      status: chamado['status'] as String?,
                      mensagemId: id,
                      podeAnexarNaMensagem: permiteAnexo,
                    ),
                  ),
                  icon: const Icon(Icons.attach_file_rounded),
                  label: const Text('Ver anexos da mensagem'),
                ),
              OutlinedButton.icon(
                onPressed: () => _abrir<void>(
                  context,
                  AnexosChamadoTela(
                    api: api,
                    rotaChamado: rota,
                    status: chamado['status'] as String?,
                  ),
                ),
                icon: const Icon(Icons.folder_open_rounded),
                label: const Text('Ver anexos do chamado'),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

class _Categorias extends StatelessWidget {
  const _Categorias({
    required this.itens,
    required this.valor,
    required this.alterar,
    this.todas = false,
  });
  final List<Dados> itens;
  final int? valor;
  final ValueChanged<int?> alterar;
  final bool todas;

  @override
  Widget build(BuildContext context) => DropdownButtonFormField<int>(
    initialValue: valor ?? (todas ? 0 : null),
    isExpanded: true,
    decoration: const InputDecoration(labelText: 'Categoria'),
    items: [
      if (todas) const DropdownMenuItem(value: 0, child: Text('Todas')),
      for (final item in itens)
        DropdownMenuItem(
          value: item['categoriaSuporteId'] as int,
          child: Text(item['nome'] as String),
        ),
    ],
    validator: todas
        ? null
        : (id) => id == null ? 'Escolha uma categoria.' : null,
    onChanged: (id) => alterar(id == 0 ? null : id),
  );
}

Future<void> abrirRelatoRespostaIa(
  BuildContext context,
  ParallelMeApi api,
  String mensagemId,
) async {
  final id = await _abrir<String>(
    context,
    _FormularioChamado(
      api: api,
      mensagemIaId: mensagemId,
    ),
  );
  if (id != null && context.mounted) {
    await _abrir<void>(context, _ChamadoTela(api: api, id: id));
  }
}

class _FormularioChamado extends StatefulWidget {
  const _FormularioChamado({
    required this.api,
    this.rotaResposta,
    this.mensagemIaId,
    this.perguntaAjuda,
  });
  final ParallelMeApi api;
  final String? rotaResposta;
  final String? mensagemIaId;
  final String? perguntaAjuda;

  @override
  State<_FormularioChamado> createState() => _FormularioChamadoState();
}

class _FormularioChamadoState extends State<_FormularioChamado> {
  final _form = GlobalKey<FormState>();
  late final _assunto = TextEditingController(
    text: widget.mensagemIaId != null
        ? 'Relato sobre uma resposta da IA'
        : widget.perguntaAjuda != null
        ? 'Dúvida da Central de Ajuda'
        : null,
  );
  late final _mensagem = TextEditingController(text: widget.perguntaAjuda);
  late Future<List<Dados>> _categorias = widget.api.listar(
    '$_suporte/categorias',
  );
  int? _categoria;
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _assunto.dispose();
    _mensagem.dispose();
    super.dispose();
  }

  Future<void> _enviar() async {
    final rota = widget.rotaResposta;
    if (_ocupado ||
        !_form.currentState!.validate() ||
        (rota == null && _categoria == null))
      return;
    final relato = widget.mensagemIaId;
    final descricao = relato == null
        ? _mensagem.text.trim()
        : "Referência da resposta: $relato\n\n${_mensagem.text.trim()}";
    final confirmou = await revisarAcao(
      context,
      titulo: rota == null
          ? 'Revisar novo chamado'
          : 'Revisar resposta ao suporte',
      item: rota == null ? _assunto.text.trim() : 'Resposta ao chamado',
      efeito: 'O texto será enviado ao atendimento do ParallelMe.',
      confirmar: 'Enviar ao suporte',
      icone: Icons.support_agent_rounded,
      dados: [('Mensagem', descricao)],
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final dados = await widget.api.gravar(
        'POST',
        rota ?? '$_suporte/chamados',
        {
          if (rota == null) ...{
            'categoriaSuporteId': _categoria,
            'assunto': _assunto.text.trim(),
            'descricao': descricao,
          } else
            'mensagem': _mensagem.text.trim(),
        },
      );
      final id = rota == null ? objeto(dados)['chamadoId'] as String : '';
      if (mounted && rota == null) {
        await mostrarFinalizacaoFluxo(
          context,
          titulo: 'Chamado registrado',
          resumo: 'Abra o chamado para acompanhar as respostas do atendimento.',
          voltar: 'Ver chamado',
          detalhes: [('Assunto', _assunto.text.trim()), ('Referência', id)],
        );
      }
      if (mounted) Navigator.of(context).pop(id);
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupado = false;
          _erro =
              erro is ApiFalha && erro.codigo == 'SUPORTE_CHAMADO_FINALIZADO'
              ? 'Este chamado foi finalizado.'
              : erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) {
    final novo = widget.rotaResposta == null;
    return PopScope(
      canPop: !_ocupado,
      child: Scaffold(
        appBar: AppBar(
          title: Text(
            widget.mensagemIaId != null
                ? 'Sinalizar resposta da IA'
                : novo
                ? 'Abrir chamado'
                : 'Responder chamado',
          ),
        ),
        body: Form(
          key: _form,
          child: ColunaCentral(
            largura: 700,
            children: [
              if (widget.mensagemIaId != null)
                const Aviso(
                  'O suporte recebe a referência da resposta e o que você escrever aqui.',
                ),
              if (novo) ...[
                FutureBuilder<List<Dados>>(
                  future: _categorias,
                  builder: (context, estado) {
                    if (estado.hasError)
                      return OutlinedButton(
                        onPressed: () => setState(
                          () => _categorias = widget.api.listar(
                            '$_suporte/categorias',
                          ),
                        ),
                        child: const Text(
                          'Tentar carregar categorias novamente',
                        ),
                      );
                    if (!estado.hasData) return const LinearProgressIndicator();
                    if (estado.data!.isEmpty)
                      return const Aviso('Nenhuma categoria disponível.');
                    return _Categorias(
                      itens: estado.data!,
                      valor: _categoria,
                      alterar: (id) {
                        if (!_ocupado) setState(() => _categoria = id);
                      },
                    );
                  },
                ),
                const SizedBox(height: 12),
                TextFormField(
                  controller: _assunto,
                  enabled: !_ocupado,
                  validator: obrigatorio,
                  maxLength: 200,
                  decoration: const InputDecoration(labelText: 'Assunto'),
                ),
                const SizedBox(height: 8),
              ],
              TextFormField(
                controller: _mensagem,
                enabled: !_ocupado,
                validator: obrigatorio,
                minLines: 4,
                maxLines: 9,
                maxLength: widget.mensagemIaId != null ? 3900 : novo ? 4000 : 6000,
                decoration: InputDecoration(
                  labelText: novo ? 'Descreva o que aconteceu' : 'Mensagem',
                ),
              ),
              if (_erro != null) Aviso(_erro!, erro: true),
              const SizedBox(height: 14),
              AcaoPrincipal(
                'Enviar',
                ocupado: _ocupado,
                acao: novo && _categoria == null ? null : _enviar,
              ),
            ],
          ),
        ),
      ),
    );
  }
}
