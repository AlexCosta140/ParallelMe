part of 'minha_agenda.dart';

class _AssistenteAgenda extends StatefulWidget {
  const _AssistenteAgenda({required this.agenda, required this.editar});

  final AgendaPessoal agenda;
  final Future<void> Function(ItemAgenda?, _RascunhoAgenda?) editar;

  @override
  State<_AssistenteAgenda> createState() => _AssistenteAgendaState();
}

class _AssistenteAgendaState extends State<_AssistenteAgenda> {
  final _entrada = TextEditingController();
  FlutterTts? _voz;
  String? _resposta;
  _RascunhoAgenda? _rascunho;
  List<ItemAgenda> _paraEditar = [];
  bool _lendo = false;
  Object? _erroVoz;

  static final _nota = RegExp(r'^anote (.+)$', caseSensitive: false);
  static final _editar = RegExp(r'^edit(?:e|ar) (.+)$', caseSensitive: false);
  static final _lembrete = RegExp(
    r'^me lembre (hoje|amanh[ãa]|todo dia|todos os dias|todo dia (\d{1,2})|dia (\d{1,2})/(\d{1,2})/(\d{4}))\s+(?:às|as)\s+(\d{1,2})(?:h|:)(\d{2})?\s+(?:de )?(.+)$',
    caseSensitive: false,
  );

  void _consultar([String? sugestao]) {
    final texto = (sugestao ?? _entrada.text).trim();
    if (texto.isEmpty) return;
    _entrada.text = texto;
    final base = diaAgenda(noFusoPreferido(context, DateTime.now()));
    final resposta = _interpretar(texto, base);
    setState(() {
      _resposta = resposta.$1;
      _rascunho = resposta.$2;
      _paraEditar = resposta.$3;
      _erroVoz = null;
    });
  }

  (String, _RascunhoAgenda?, List<ItemAgenda>) _interpretar(
    String texto,
    DateTime hoje,
  ) {
    final pedindoEdicao = _editar.firstMatch(texto);
    if (pedindoEdicao != null) {
      final busca = pedindoEdicao[1]!.trim().toLowerCase();
      final itens = widget.agenda.itens
          .where((item) => item.titulo.toLowerCase().contains(busca))
          .toList();
      return (
        itens.isEmpty
            ? 'Não encontrei esse item.'
            : 'Escolha o item que deseja editar.',
        null,
        itens,
      );
    }

    if (_nota.firstMatch(texto) case final RegExpMatch nota) {
      return (
        'Confira a anotação e salve na agenda.',
        _RascunhoAgenda(nota[1]!.trim()),
        [],
      );
    }

    if (_lembrete.firstMatch(texto) case final RegExpMatch lembrete) {
      final hora = int.parse(lembrete[6]!);
      final minuto = int.tryParse(lembrete[7] ?? '') ?? 0;
      final titulo = lembrete[8]!.trim();
      final periodo = lembrete[1]!.toLowerCase();
      var repeticao = RepeticaoAgenda.unica;
      var dia = hoje;
      if (periodo.startsWith('amanh')) {
        dia = hoje.add(const Duration(days: 1));
      } else if (lembrete[2] case final String mensal) {
        repeticao = RepeticaoAgenda.mensal;
        final diaDoMes = int.parse(mensal);
        if (diaDoMes < 1 || diaDoMes > 31) {
          return ('Use um dia do mês entre 1 e 31.', null, []);
        }
        var mes = DateTime.utc(hoje.year, hoje.month, 1);
        dia = DateTime.utc(mes.year, mes.month, diaDoMes);
        while (dia.isBefore(hoje) || dia.month != mes.month) {
          mes = DateTime.utc(mes.year, mes.month + 1, 1);
          dia = DateTime.utc(mes.year, mes.month, diaDoMes);
        }
      } else if (periodo.startsWith('todo')) {
        repeticao = RepeticaoAgenda.diaria;
      } else if (lembrete[3] case final String diaEscrito) {
        final numero = int.parse(diaEscrito);
        final mes = int.parse(lembrete[4]!);
        final ano = int.parse(lembrete[5]!);
        dia = DateTime.utc(ano, mes, numero);
        if (ano < 2000 || ano > 2099 || dia.day != numero || dia.month != mes) {
          return ('Informe uma data válida no formato dia/mês/ano.', null, []);
        }
      }

      if (hora > 23 || minuto > 59 || titulo.isEmpty) {
        return ('Informe um horário válido e o que deseja lembrar.', null, []);
      }
      return (
        'Confira a data e o horário antes de salvar.',
        _RascunhoAgenda(
          titulo,
          dia: dia,
          hora: TimeOfDay(hour: hora, minute: minuto),
          repeticao: repeticao,
        ),
        [],
      );
    }

    final pergunta = texto.toLowerCase();
    if (pergunta.contains('pendente') || pergunta.contains('atrasado')) {
      return (
        _resumo(widget.agenda.pendentes, 'Nenhum compromisso pendente.'),
        null,
        [],
      );
    }
    if (pergunta.contains('hoje') || pergunta.contains('amanh')) {
      final data = pergunta.contains('amanh')
          ? hoje.add(const Duration(days: 1))
          : hoje;
      final doDia = <OcorrenciaAgenda>[];
      for (final item in widget.agenda.itens) {
        final inicio = item.inicio;
        if (inicio == null || diaAgenda(inicio).isAfter(data)) continue;
        final ocorre = switch (item.repeticao) {
          RepeticaoAgenda.unica => diaAgenda(inicio) == data,
          RepeticaoAgenda.diaria => true,
          RepeticaoAgenda.mensal => inicio.day == data.day,
        };
        if (ocorre) doDia.add(OcorrenciaAgenda(item, data));
      }
      doDia.sort((a, b) => a.quando.compareTo(b.quando));
      return (
        _resumo(
          doDia,
          'Nenhum compromisso para ${data == hoje ? 'hoje' : 'amanhã'}.',
        ),
        null,
        [],
      );
    }
    if (pergunta.contains('próxim') || pergunta.contains('proxim')) {
      return (
        _resumo(widget.agenda.futuras, 'Nenhum compromisso futuro.'),
        null,
        [],
      );
    }
    return (
      'Experimente “O que tenho hoje?”, “Quais estão pendentes?”, “Me lembre amanhã às 9h de ligar para Ana” ou “Anote ideia para sábado”.',
      null,
      [],
    );
  }

  String _resumo(List<OcorrenciaAgenda> ocorrencias, String vazio) {
    if (ocorrencias.isEmpty) return vazio;
    return [
      for (final ocorrencia in ocorrencias.take(12))
        '${_formatarInstanteAgenda(context, ocorrencia.quando)} · ${ocorrencia.item.titulo}',
      if (ocorrencias.length > 12) 'Veja os demais itens na Minha Agenda.',
    ].join('\n');
  }

  Future<void> _ouvir() async {
    final resposta = _resposta;
    if (resposta == null || _lendo) return;
    final voz = _voz ??= FlutterTts();
    setState(() {
      _lendo = true;
      _erroVoz = null;
    });
    try {
      await voz.awaitSpeakCompletion(true);
      await voz.setLanguage('pt-BR');
      if (await voz.speak(resposta) != 1 && mounted) {
        setState(
          () => _erroVoz =
              'A leitura em voz alta está indisponível neste aparelho.',
        );
      }
    } catch (_) {
      if (mounted) {
        setState(
          () => _erroVoz =
              'A leitura em voz alta está indisponível neste aparelho.',
        );
      }
    } finally {
      if (mounted) setState(() => _lendo = false);
    }
  }

  @override
  void dispose() {
    _entrada.dispose();
    final voz = _voz;
    if (voz != null) {
      unawaited(voz.stop().then<void>((_) {}).catchError((Object _) {}));
    }
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Assistente da agenda')),
    body: ColunaCentral(
      largura: 680,
      children: [
        TextField(
          controller: _entrada,
          textInputAction: TextInputAction.send,
          onSubmitted: (_) => _consultar(),
          maxLength: 240,
          decoration: const InputDecoration(
            labelText: 'O que você quer fazer?',
            hintText: 'O que tenho hoje?',
          ),
        ),
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            FilledButton.icon(
              onPressed: () => _consultar(),
              icon: const Icon(Icons.send_rounded),
              label: const Text('Enviar'),
            ),
            for (final sugestao in [
              'O que tenho hoje?',
              'Próximos compromissos',
              'Quais estão pendentes?',
            ])
              ActionChip(
                label: Text(sugestao),
                onPressed: () => _consultar(sugestao),
              ),
          ],
        ),
        if (_resposta case final String resposta) ...[
          const SizedBox(height: 16),
          Semantics(liveRegion: true, child: Aviso(resposta)),
          if (_erroVoz case final String erro) Aviso(erro, erro: true),
          Align(
            alignment: Alignment.centerLeft,
            child: TextButton.icon(
              onPressed: _lendo ? null : _ouvir,
              icon: const Icon(Icons.volume_up_outlined),
              label: Text(_lendo ? 'Lendo…' : 'Ouvir resposta'),
            ),
          ),
        ],
        if (_rascunho case final _RascunhoAgenda rascunho)
          FilledButton(
            onPressed: () => widget.editar(null, rascunho),
            child: const Text('Revisar na agenda'),
          ),
        for (final item in _paraEditar)
          Card(
            child: ListTile(
              title: Text(item.titulo),
              trailing: const Icon(Icons.edit_outlined),
              onTap: () => widget.editar(item, null),
            ),
          ),
      ],
    ),
  );
}
