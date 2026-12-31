part of 'administracao.dart';

enum _TipoCampo { texto, inteiro, decimal, booleano, data, uuid }

class _CampoGestao {
  const _CampoGestao(
    this.chave,
    this.rotulo, {
    this.tipo = _TipoCampo.texto,
    this.max = 200,
    this.minTexto = 0,
    this.opcional = false,
    this.opcoes = const {},
    this.minimo,
    this.maximo,
    this.padrao,
    this.formato,
    this.somenteLeitura = false,
    this.senha = false,
    this.exigeConfirmacao = false,
    this.ajuda,
  });
  final String chave;
  final String rotulo;
  final _TipoCampo tipo;
  final int max;
  final int minTexto;
  final bool opcional;
  final Map<String, String> opcoes;
  final num? minimo;
  final num? maximo;
  final Object? padrao;
  final String? formato;
  final bool somenteLeitura;
  final bool senha;
  final bool exigeConfirmacao;
  final String? ajuda;
}

class _AcaoGestao {
  const _AcaoGestao(
    this.origem,
    this.titulo,
    this.metodo,
    this.rota,
    this.permissao, {
    this.campos = const [],
    this.versao,
    this.gerarId,
    this.grupoOperacional = false,
    this.permissaoExtra,
    this.campoEstado,
    this.estadoExigido,
    this.outrosEstados = const [],
    this.permissaoAlternativa,
    this.segmentosDoItem = const {},
    this.aviso,
    this.efeitoRevisao,
    this.tituloFinalizacao,
    this.camposRevisao = const [],
  });
  final String origem;
  final String titulo;
  final String metodo;
  final String rota;
  final String permissao;
  final List<_CampoGestao> campos;
  final String? versao;
  final String? gerarId;
  final bool grupoOperacional;
  final String? permissaoExtra;
  final String? campoEstado;
  final Object? estadoExigido;
  final List<Object> outrosEstados;
  final String? permissaoAlternativa;
  final Map<String, String> segmentosDoItem;
  final String? aviso;
  final String? efeitoRevisao;
  final String? tituloFinalizacao;
  final List<String> camposRevisao;

  bool disponivel(Set<String> codigos, Dados? item, String? id) =>
      (codigos.contains(permissao) || codigos.contains(permissaoAlternativa)) &&
      (permissaoExtra == null || codigos.contains(permissaoExtra)) &&
      (campoEstado == null ||
          item?[campoEstado] == estadoExigido ||
          outrosEstados.contains(item?[campoEstado])) &&
      (!rota.contains('{id}') || id != null) &&
      segmentosDoItem.values.every((campo) => item?[campo] != null) &&
      (versao == null || item?[versao] != null);
}

List<Widget> _botoesGestao(
  BuildContext context,
  ParallelMeApi api,
  Set<String> codigos,
  String origem,
  VoidCallback atualizado, {
  Dados? item,
  String? id,
}) {
  final acoes = [
    ..._acoesGestao,
    ..._acoesPrivacidadeContinuidade,
    ..._acoesAtendimento,
    ..._acoesCatalogos,
  ]
      .where(
        (acao) => acao.origem == origem && acao.disponivel(codigos, item, id),
      )
      .toList();
  if (acoes.isEmpty) return const [];
  return [
    Wrap(
      spacing: 8,
      runSpacing: 8,
      children: [
        for (final acao in acoes)
          OutlinedButton(
            child: Text(acao.titulo),
            onPressed: () async {
              final mudou = await Navigator.of(context).push<bool>(
                MaterialPageRoute(
                  builder: (_) => _FormularioGestao(
                    api: api,
                    acao: acao,
                    item: item,
                    id: id,
                  ),
                ),
              );
              if (context.mounted && mudou == true) atualizado();
            },
          ),
      ],
    ),
  ];
}

class _FormularioGestao extends StatefulWidget {
  const _FormularioGestao({
    required this.api,
    required this.acao,
    this.item,
    this.id,
  });
  final ParallelMeApi api;
  final _AcaoGestao acao;
  final Dados? item;
  final String? id;

  @override
  State<_FormularioGestao> createState() => _FormularioGestaoState();
}

class _FormularioGestaoState extends State<_FormularioGestao> {
  final _form = GlobalKey<FormState>();
  final _controles = <String, TextEditingController>{};
  final _escolhas = <String, Object?>{};
  late final _novoId = novoUuid();
  late Future<List<Dados>> _dados = _carregar();
  bool _ocupado = false;
  String? _erro;

  Future<List<Dados>> _carregar() async {
    if (!widget.acao.grupoOperacional) return const [];
    return lista((await widget.api.obter(widget.acao.rota))['parametros']);
  }

  @override
  void dispose() {
    for (final controle in _controles.values) {
      controle.dispose();
    }
    super.dispose();
  }

  Object? _inicial(_CampoGestao campo) =>
      widget.item?[campo.chave.split('.').last] ?? campo.padrao;

  String _textoInicial(_CampoGestao campo) {
    final valor = _inicial(campo);
    if (campo.tipo == _TipoCampo.data && valor is String) {
      final data = DateTime.tryParse(valor);
      if (data != null) return data.toUtc().toIso8601String();
    }
    return valor?.toString() ?? '';
  }

  TextEditingController _controle(_CampoGestao campo) => _controles.putIfAbsent(
    campo.chave,
    () => TextEditingController(text: _textoInicial(campo)),
  );

  Object? _valor(_CampoGestao campo) {
    if (campo.tipo == _TipoCampo.booleano)
      return _escolhas[campo.chave] ?? _inicial(campo) ?? false;
    if (campo.opcoes.isNotEmpty) {
      final escolha = _escolhas[campo.chave] ?? _inicial(campo);
      return escolha == '' ? null : escolha;
    }
    final entrada = _controle(campo).text;
    final texto = campo.senha ? entrada : entrada.trim();
    if (texto.isEmpty) return null;
    return switch (campo.tipo) {
      _TipoCampo.inteiro => int.tryParse(texto),
      _TipoCampo.decimal => num.tryParse(texto.replaceAll(',', '.')),
      _TipoCampo.data => DateTime.tryParse(texto)?.toUtc().toIso8601String(),
      _ => texto,
    };
  }

  String? _validar(_CampoGestao campo, String? entrada) {
    final texto = (campo.senha ? entrada : entrada?.trim()) ?? '';
    if (texto.isEmpty) return campo.opcional ? null : 'Preencha este campo.';
    if (texto.length < campo.minTexto)
      return 'Informe pelo menos ${campo.minTexto} caracteres.';
    if (campo.formato != null && !RegExp(campo.formato!).hasMatch(texto))
      return 'Use o formato indicado.';
    final valor = _valor(campo);
    if (campo.tipo == _TipoCampo.uuid &&
        (!RegExp(
              r'^[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}$',
            ).hasMatch(texto) ||
            texto == '00000000-0000-0000-0000-000000000000'))
      return 'Informe um identificador UUID válido.';
    if (campo.tipo == _TipoCampo.data &&
        (valor == null ||
            !RegExp(
              r'^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}.*(?:Z|[+-]\d{2}:\d{2})$',
            ).hasMatch(texto))) {
      return 'Informe data, hora e fuso. Exemplo: 2026-12-20T14:00:00Z.';
    }
    if (campo.tipo == _TipoCampo.inteiro || campo.tipo == _TipoCampo.decimal) {
      if (valor is! num ||
          !valor.isFinite ||
          (campo.minimo != null && valor < campo.minimo!) ||
          (campo.maximo != null && valor > campo.maximo!))
        return 'Informe um número dentro do intervalo indicado.';
    }
    return null;
  }

  List<_CampoGestao> _parametros(List<Dados> dados) => [
    for (final item in dados)
      _CampoGestao(
        "parametro:${item['chave']}",
        item['nome'] as String,
        tipo: _TipoCampo.inteiro,
        padrao: item['valor'],
        minimo: item['minimo'] as num?,
        maximo: item['maximo'] as num?,
        somenteLeitura: item['editavel'] != true,
      ),
  ];

  String _rotuloRevisao(_CampoGestao campo, Object valor) {
    if (valor is bool) return valor ? 'Sim' : 'Não';
    return campo.opcoes[valor.toString()] ?? valor.toString();
  }

  Future<bool> _revisar(
    String efeito,
    List<_CampoGestao> campos,
    Map<String, Object?> valores,
  ) {
    final acao = widget.acao;
    final item = widget.item;
    final referencia = widget.id;
    final nome = item?['nome'] ?? item?['titulo'];
    final destino = nome is String && nome.trim().isNotEmpty
        ? nome
        : item == null && referencia == null
        ? 'Novo registro'
        : 'Registro selecionado';
    return revisarAcao(
      context,
      titulo: acao.titulo,
      item: destino,
      efeito: efeito,
      confirmar: acao.titulo,
      icone: acao.metodo == 'DELETE'
          ? Icons.remove_circle_outline
          : Icons.fact_check_outlined,
      dados: [
        if (referencia != null) ('Referência', referencia),
        if (item?['usuarioId']
            case final String usuario when acao.origem == 'pedido-desidentificacao')
          ('Conta vinculada', usuario),
        if (item?['valor']
            case final num valor when acao.origem == 'parametros')
          ('Valor atual', valor.toString()),
        if (item?['numeroProtocolo'] case final Object protocolo)
          ('Protocolo', protocolo.toString()),
        if (item?['escopoNome'] case final String escopo)
          ('Escopo', escopo),
        for (final campo in campos)
          if (valores[campo.chave]
              case final Object valor when !campo.senha &&
                  acao.camposRevisao.contains(campo.chave))
            (campo.rotulo, _rotuloRevisao(campo, valor)),
      ],
      complemento: acao.aviso == null ? null : Text(acao.aviso!),
    );
  }

  Future<void> _enviar(
    List<Dados> parametros,
    List<_CampoGestao> campos,
  ) async {
    if (_ocupado || !_form.currentState!.validate()) return;
    if (campos.any((campo) => campo.exigeConfirmacao && _valor(campo) != true)) {
      setState(() => _erro = 'Marque a confirmação para continuar.');
      return;
    }
    final acao = widget.acao;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final valores = {for (final campo in campos) campo.chave: _valor(campo)};
      if (acao.efeitoRevisao case final String efeito) {
        final confirmou = await _revisar(efeito, campos, valores);
        if (!confirmou || !mounted) return;
      }
      final alvo = valores['@alvo'];
      final caminho = Uri(
        pathSegments: [
          for (final parte in acao.rota.split('/'))
            switch (parte) {
              '{id}' => widget.id!,
              '{alvo}' => valores.remove('@alvo') as String,
              _ => acao.segmentosDoItem.containsKey(parte)
                  ? widget.item![acao.segmentosDoItem[parte]!].toString()
                  : parte,
            },
        ],
      ).toString();
      final corpo = <String, dynamic>{};
      for (final campo in valores.entries) {
        if (campo.key.startsWith('parametro:')) continue;
        final partes = campo.key.split('.');
        if (partes.length == 1) {
          corpo[campo.key] = campo.value;
        } else {
          final grupo =
              corpo.putIfAbsent(partes.first, () => <String, dynamic>{})
                  as Dados;
          grupo[partes.last] = campo.value;
        }
      }
      if (acao.versao case final String campo)
        corpo[campo] = widget.item![campo];
      if (acao.gerarId case final String campo) corpo[campo] = _novoId;
      if (acao.grupoOperacional) {
        corpo['parametros'] = [
          for (final item in parametros)
            {
              'chave': item['chave'],
              'valor': valores["parametro:${item['chave']}"],
              'versaoRegistro': item['versaoRegistro'],
            },
        ];
      }
      Object? resposta;
      if (acao.metodo == 'DELETE') {
        await widget.api.excluir(
          caminho,
          versao: acao.versao == null ? null : widget.item![acao.versao].toString(),
        );
      } else {
        resposta = await widget.api.gravar(acao.metodo, caminho, corpo);
      }
      if (!mounted) return;
      if (acao.tituloFinalizacao case final String titulo) {
        final item = widget.item;
        final retorno = resposta is Dados ? resposta : null;
        final nome = valores['nome'] ??
            valores['titulo'] ??
            valores['conteudo.titulo'] ??
            valores['texto.titulo'] ??
            item?['nome'] ??
            item?['titulo'];
        final referencia =
            retorno?['perfilId'] ??
            retorno?['administradorId'] ??
            retorno?['avisoId'] ??
            retorno?['incidenteId'] ??
            retorno?['componenteId'] ??
            retorno?['pedidoId'] ??
            retorno?['ensaioId'] ??
            (acao.gerarId == null ? widget.id : _novoId);

        await mostrarFinalizacaoFluxo(
          context,
          titulo: titulo,
          resumo: 'Volte à tela de origem para consultar os dados atualizados.',
          voltar: 'Voltar ao painel',
          detalhes: [
            if (nome is String && nome.trim().isNotEmpty) ('Registro', nome),
            if (referencia case final String id) ('Referência', id),
            if (alvo case final String destino) ('Alvo da operação', destino),
            if (item?['numeroProtocolo'] case final Object protocolo)
              ('Protocolo', protocolo.toString()),
          ],
        );
      } else {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('Alteração registrada.')),
        );
      }
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Widget _campo(_CampoGestao campo) {
    final rotulo = campo.rotulo;
    if (campo.tipo == _TipoCampo.booleano) {
      return SwitchListTile(
        title: Text(rotulo),
        value: _valor(campo) == true,
        onChanged: _ocupado
            ? null
            : (valor) => setState(() => _escolhas[campo.chave] = valor),
      );
    }
    if (campo.opcoes.isNotEmpty) {
      final inicial = _valor(campo) as String?;
      return DropdownButtonFormField<String>(
        initialValue: campo.opcoes.containsKey(inicial)
            ? inicial
            : (campo.opcional ? '' : null),
        isExpanded: true,
        decoration: InputDecoration(labelText: rotulo),
        items: [
          if (campo.opcional)
            const DropdownMenuItem(value: '', child: Text('Sem alteração')),
          for (final opcao in campo.opcoes.entries)
            DropdownMenuItem(value: opcao.key, child: Text(opcao.value)),
        ],
        validator: (valor) => valor == null && !campo.opcional
            ? 'Selecione uma opção.'
            : null,
        onChanged: _ocupado
            ? null
            : (valor) => setState(() => _escolhas[campo.chave] = valor),
      );
    }
    return TextFormField(
      controller: _controle(campo),
      enabled: !_ocupado,
      readOnly: campo.somenteLeitura,
      obscureText: campo.senha,
      autocorrect: !campo.senha,
      enableSuggestions: !campo.senha,
      maxLength: campo.max,
      maxLines: !campo.senha && campo.max >= 1000 && campo.tipo == _TipoCampo.texto
          ? 6
          : 1,
      keyboardType:
          campo.tipo == _TipoCampo.inteiro || campo.tipo == _TipoCampo.decimal
          ? TextInputType.numberWithOptions(
              signed: campo.minimo == null || campo.minimo! < 0,
              decimal: campo.tipo == _TipoCampo.decimal,
            )
          : TextInputType.text,
      decoration: InputDecoration(
        labelText: rotulo,
        helperText: campo.ajuda ?? (campo.tipo == _TipoCampo.data
            ? 'Use AAAA-MM-DDThh:mm:ssZ ou informe o fuso.'
            : campo.minimo != null && campo.maximo != null
            ? 'De ${campo.minimo} a ${campo.maximo}'
            : null),
      ),
      validator: (texto) => _validar(campo, texto),
    );
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: Text(widget.acao.titulo)),
      body: Leitura(
        futuro: _dados,
        recarregar: () => setState(() => _dados = _carregar()),
        montar: (parametros) {
          final campos = [..._parametros(parametros), ...widget.acao.campos];
          return ColunaCentral(
            largura: 760,
            children: [
              PainelCosmos(
                child: Form(
                  key: _form,
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      if (widget.acao.aviso case final String aviso)
                        Aviso(aviso),
                      if (widget.item case final Dados item)
                        if (item['nome'] ?? item['titulo'] ?? item['produto']
                            case final String titulo)
                          Text(
                            titulo,
                            style: Theme.of(context).textTheme.titleLarge,
                          ),
                      if (campos.isEmpty)
                        Text(
                          'Confirme para executar: ${widget.acao.titulo.toLowerCase()}.',
                        ),
                      for (final campo in campos)
                        Padding(
                          padding: const EdgeInsets.only(bottom: 10),
                          child: _campo(campo),
                        ),
                      if (_erro != null) Aviso(_erro!, erro: true),
                      if (_ocupado) const LinearProgressIndicator(),
                      const SizedBox(height: 12),
                      FilledButton(
                        onPressed: _ocupado
                            ? null
                            : () => _enviar(parametros, campos),
                        child: const Text('Confirmar alteração'),
                      ),
                    ],
                  ),
                ),
              ),
            ],
          );
        },
      ),
    ),
  );
}
