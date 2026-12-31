part of 'administracao.dart';

// Cada métrica usa uma escala própria. Contagens e durações não são somadas.
const _analisesOperacionais = {
  'volume-diario': 'Compare o movimento de abertura, resolução e encerramento ao longo dos dias.',
  'demanda-por-hora': 'Identifique os horários com maior volume de aberturas. As horas são exibidas em UTC.',
  'demanda-por-origem':
      'Compare o volume de chamados entre as origens registradas.',
  'atividade-mensagens': 'Consulte a atividade diária de usuários, respostas públicas e notas internas.',
  'tempo-primeira-resposta': 'Compare os tempos médios por dia. A amostra indica quantos chamados entraram no cálculo.',
  'tempo-resolucao': 'Compare os tempos médios de resolução por dia e o tamanho de cada amostra.',
  'reaberturas-por-categoria':
      'Veja o volume de chamados e de eventos de reabertura de cada categoria.',
  'satisfacao-por-categoria': 'Veja quantas avaliações foram registradas em cada faixa de estrelas por categoria.',
  'cumprimento-por-categoria': 'Compare respostas e resoluções dentro do prazo, fora do prazo e ainda pendentes.',
  'idade-fila':
      'Veja a distribuição da idade dos chamados em cada situação da fila.',
  'carga-por-atendente':
      'Compare a carga dos atendentes na página atual da consulta.',
  'atribuicoes-diarias': 'Acompanhe o volume diário de atribuições iniciais, transferências e liberações.',
};

class _AnaliseOperacionalTela extends StatefulWidget {
  const _AnaliseOperacionalTela({
    required this.consulta,
    required this.contexto,
    required this.itens,
    this.periodo,
    this.categoria,
  });

  final _ConsultaOperacional consulta;
  final String contexto;
  final List<Dados> itens;
  final DateTimeRange? periodo;
  final int? categoria;

  @override
  State<_AnaliseOperacionalTela> createState() =>
      _AnaliseOperacionalTelaState();
}

class _AnaliseOperacionalTelaState extends State<_AnaliseOperacionalTela> {
  late final Map<String, String> _indicadores = {
    for (final campo in widget.consulta.campos.entries)
      if (campo.key != 'estrelas' &&
          widget.itens.any((item) => item[campo.key] is num))
        campo.key: campo.value,
  };
  String? _indicador;
  bool _ordenar = false;

  String _identificar(BuildContext context, Dados item) {
    final chave = widget.consulta.campoTitulo;
    if (chave == null) return 'Registro';
    return [
      switch (chave) {
        'horaUtc' => '${item[chave]}h UTC',
        'categoriaId' =>
          item[chave] == null ? 'Sem categoria' : 'Categoria ${item[chave]}',
        'responsavelId' =>
          item[chave] == null ? 'Sem responsável' : 'Atendente ${item[chave]}',
        _ => _valorOperacional(
          context,
          chave,
          item[chave] ?? 'Sem identificação',
        ),
      },
      if (item['estrelas'] case final num estrelas)
        estrelas == 1 ? '1 estrela' : '$estrelas estrelas',
    ].join(' · ');
  }

  @override
  Widget build(BuildContext context) {
    final chave = _indicador ?? _indicadores.keys.firstOrNull;
    final pontos = [
      for (final item in widget.itens)
        if (item[chave] case final num valor when valor.isFinite && valor >= 0)
          (_identificar(context, item), valor),
    ];
    if (_ordenar) {
      pontos.sort((a, b) {
        final ordem = b.$2.compareTo(a.$2);
        return ordem == 0 ? a.$1.compareTo(b.$1) : ordem;
      });
    }
    final maximo = pontos.fold<num>(
      0,
      (maior, ponto) => ponto.$2 > maior ? ponto.$2 : maior,
    );
    final intervalo = widget.periodo;
    return Scaffold(
      appBar: AppBar(title: Text(widget.consulta.titulo)),
      body: ColunaCentral(
        largura: 900,
        children: [
          Text(widget.contexto),
          if (intervalo != null)
            Text(
              '${prazoFormatado(context, diaIso(intervalo.start))} a ${prazoFormatado(context, diaIso(intervalo.end))}',
            ),
          if (widget.categoria case final int categoria)
            Text('Categoria $categoria'),
          const SizedBox(height: 12),
          if (chave == null)
            const Aviso(
              'A consulta não retornou valores numéricos para analisar.',
            )
          else ...[
            DropdownButtonFormField<String>(
              initialValue: chave,
              isExpanded: true,
              decoration: const InputDecoration(labelText: 'Indicador'),
              items: [
                for (final indicador in _indicadores.entries)
                  DropdownMenuItem(
                    value: indicador.key,
                    child: Text(indicador.value),
                  ),
              ],
              onChanged: (valor) => setState(() => _indicador = valor),
            ),
            SwitchListTile(
              title: const Text('Mostrar maiores valores primeiro'),
              value: _ordenar,
              onChanged: (valor) => setState(() => _ordenar = valor),
            ),
            for (final (rotulo, valor) in pontos)
              Padding(
                padding: const EdgeInsets.only(bottom: 10),
                child: PainelCosmos(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(rotulo),
                      Text(
                        _valorOperacional(context, chave, valor),
                        style: Theme.of(context).textTheme.titleMedium,
                      ),
                      const SizedBox(height: 6),
                      ExcludeSemantics(
                        child: LinearProgressIndicator(
                          value: maximo > 0 ? (valor / maximo).toDouble() : 0,
                        ),
                      ),
                    ],
                  ),
                ),
              ),
          ],
        ],
      ),
    );
  }
}

class _DetalheOperacional {
  const _DetalheOperacional(
    this.titulo, {
    this.camposExtras = const {},
    this.camposLongos = const {},
    this.transicao,
  });

  final String titulo;
  final Map<String, String> camposExtras;
  final Map<String, String> camposLongos;
  final (String, String)? transicao;
}

const _detalhesOperacionais = {
  'meta-historico': _DetalheOperacional('Versão da meta de atendimento'),
  'revisoes-artigo': _DetalheOperacional(
    'Revisão editorial do artigo',
    camposLongos: {'resumo': 'Resumo', 'conteudo': 'Conteúdo'},
  ),
  'historico-lgpd': _DetalheOperacional(
    'Evento da solicitação LGPD',
    camposExtras: {'historicoSolicitacaoId': 'Identificador do evento'},
    camposLongos: {'descricao': 'Descrição'},
    transicao: ('statusAnterior', 'statusNovo'),
  ),
  'politica-lgpd-historico': _DetalheOperacional(
    'Evento da política de privacidade',
    camposExtras: {'auditoriaAdministrativaId': 'Identificador da auditoria'},
    camposLongos: {
      'dadosAnteriores': 'Dados anteriores',
      'dadosNovos': 'Dados registrados',
    },
  ),
  'conciliacao-eventos': _DetalheOperacional(
    'Evento financeiro da conciliação',
    camposExtras: {'eventoId': 'Identificador do evento'},
    camposLongos: {'anotacao': 'Anotação'},
  ),
  'conciliacao-estornos': _DetalheOperacional('Detalhe do estorno'),
  'entrega-email-tentativas': _DetalheOperacional(
    'Tentativa de entrega do e-mail',
  ),
  'parametro-historico': _DetalheOperacional(
    'Alteração do parâmetro',
    camposExtras: {'operadorUsuarioId': 'Operador'},
    camposLongos: {'motivo': 'Motivo'},
    transicao: ('valorAnterior', 'valorNovo'),
  ),
  'chamado-prioridade-historico': _DetalheOperacional(
    'Alteração de prioridade',
    camposLongos: {'motivo': 'Motivo'},
    transicao: ('anterior', 'nova'),
  ),
  'historico-configuracao-ia': _DetalheOperacional(
    'Versão dos parâmetros de IA',
  ),
  'chamado-atribuicoes': _DetalheOperacional(
    'Alteração do responsável pelo chamado',
    camposExtras: {'atribuicaoId': 'Identificador da atribuição'},
    transicao: ('responsavelAnteriorId', 'responsavelId'),
  ),
};

class _RegistroOperacionalTela extends StatelessWidget {
  const _RegistroOperacionalTela({
    required this.consulta,
    required this.detalhe,
    required this.item,
  });

  final _ConsultaOperacional consulta;
  final _DetalheOperacional detalhe;
  final Dados item;

  String _texto(Object valor) {
    if (valor is! String || !valor.trimLeft().startsWith('{'))
      return valor.toString();
    try {
      return const JsonEncoder.withIndent('  ').convert(jsonDecode(valor));
    } on FormatException {
      return valor;
    }
  }

  @override
  Widget build(BuildContext context) {
    final chaveTitulo = consulta.campoTitulo;
    final campos = {...consulta.campos, ...detalhe.camposExtras};
    final transicao = detalhe.transicao;
    return Scaffold(
      appBar: AppBar(title: Text(detalhe.titulo)),
      body: ColunaCentral(
        largura: 800,
        children: [
          if (chaveTitulo != null && item[chaveTitulo] != null)
            Text(
              _valorOperacional(context, chaveTitulo, item[chaveTitulo]),
              style: Theme.of(context).textTheme.headlineSmall,
            ),
          if (transicao != null)
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  for (final chave in [transicao.$1, transicao.$2])
                    _CampoDaAuditoria(
                      titulo: campos[chave]!,
                      valor: item[chave] == null
                          ? 'Sem valor registrado'
                          : _valorOperacional(context, chave, item[chave]),
                    ),
                ],
              ),
            ),
          for (final campo in campos.entries)
            if (!detalhe.camposLongos.containsKey(campo.key) &&
                campo.key != transicao?.$1 &&
                campo.key != transicao?.$2 &&
                item[campo.key] != null)
              _CampoDaAuditoria(
                titulo: campo.value,
                valor: _valorOperacional(context, campo.key, item[campo.key]),
              ),
          for (final campo in detalhe.camposLongos.entries)
            if (item[campo.key] case final Object valor)
              Padding(
                padding: const EdgeInsets.only(top: 12),
                child: PainelCosmos(
                  child: _CampoDaAuditoria(
                    titulo: campo.value,
                    valor: _texto(valor),
                  ),
                ),
              ),
        ],
      ),
    );
  }
}

class _CampoDaAuditoria extends StatelessWidget {
  const _CampoDaAuditoria({required this.titulo, required this.valor});
  final String titulo;
  final String valor;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 6),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(titulo, style: Theme.of(context).textTheme.labelLarge),
        SelectableText(valor),
      ],
    ),
  );
}
