import 'package:file_saver/file_saver.dart';
import 'package:file_selector/file_selector.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import '../api/uuid.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

const _limiteBytes = 5 * 1024 * 1024;

class AnexosChamadoTela extends StatefulWidget {
  const AnexosChamadoTela({
    super.key,
    required this.api,
    required this.rotaChamado,
    this.atendimento = false,
    this.status,
    this.mensagemId,
    this.podeAnexarNaMensagem = false,
  });

  final ParallelMeApi api;
  final String rotaChamado;
  final bool atendimento;
  final String? status;
  final String? mensagemId;
  final bool podeAnexarNaMensagem;

  @override
  State<AnexosChamadoTela> createState() => _AnexosChamadoTelaState();
}

class _AnexosChamadoTelaState extends State<AnexosChamadoTela> {
  int _versao = 0;
  String get _rota => '${widget.rotaChamado}/anexos';
  bool get _podeEnviar =>
      (widget.mensagemId == null || widget.podeAnexarNaMensagem) &&
      widget.status != 'ENCERRADO' &&
      (widget.atendimento || widget.status != 'RESOLVIDO');

  Future<void> _enviar() async {
    final enviado = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => EnviarAnexoChamadoTela(
          api: widget.api,
          rota: _rota,
          atendimento: widget.atendimento,
          mensagemId: widget.mensagemId,
        ),
      ),
    );
    if (enviado == true && mounted) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(
        widget.mensagemId != null
            ? 'Anexos da mensagem'
            : widget.atendimento
            ? 'Anexos do atendimento'
            : 'Anexos do chamado',
      ),
    ),
    body: ListaPaginada(
      api: widget.api,
      rota: switch (widget.mensagemId) {
        final String id =>
          Uri(path: _rota, queryParameters: {'mensagemId': id}).toString(),
        _ => _rota,
      },
      versao: _versao,
      vazia: widget.mensagemId == null
          ? 'Nenhum anexo disponível neste chamado.'
          : 'Nenhum arquivo vinculado a esta mensagem.',
      cabecalho: [
        if (_podeEnviar)
          Align(
            alignment: Alignment.centerLeft,
            child: FilledButton.icon(
              onPressed: _enviar,
              icon: const Icon(Icons.attach_file_rounded),
              label: const Text('Enviar anexo'),
            ),
          ),
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                leading: const Icon(Icons.description_outlined, color: ciano),
                title: Text(item['nomeArquivo'] as String),
                subtitle: Text(
                  [
                    formatarBytes(item['tamanhoBytes'] as num),
                    if (item['notaInterna'] == true) 'Nota interna',
                  ].join(' · '),
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => Navigator.of(context).push<void>(
                  MaterialPageRoute(
                    builder: (_) => _DetalheAnexoChamado(
                      api: widget.api,
                      rota: _rota,
                      item: item,
                    ),
                  ),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}

class EnviarAnexoChamadoTela extends StatefulWidget {
  const EnviarAnexoChamadoTela({
    super.key,
    required this.api,
    required this.rota,
    required this.atendimento,
    this.mensagemId,
    this.notaInterna = false,
  });

  final ParallelMeApi api;
  final String rota;
  final bool atendimento;
  final String? mensagemId;
  final bool notaInterna;

  @override
  State<EnviarAnexoChamadoTela> createState() => _EnviarAnexoChamadoTelaState();
}

class _EnviarAnexoChamadoTelaState extends State<EnviarAnexoChamadoTela> {
  XFile? _arquivo;
  String? _operacao;
  int? _tamanho;
  bool _ocupado = false;
  String? _erro;

  Future<void> _escolher() async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final arquivo = await openFile();
      if (!mounted || arquivo == null) return;
      final tamanho = await arquivo.length();
      if (!mounted) return;
      if (tamanho < 1 || tamanho > _limiteBytes) {
        setState(() => _erro = 'Escolha um arquivo não vazio de até 5 MB.');
        return;
      }
      setState(() {
        _arquivo = arquivo;
        _tamanho = tamanho;
        _operacao = novoUuid();
      });
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _enviar(XFile arquivo) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final tamanho = await arquivo.length();
      if (tamanho < 1 || tamanho > _limiteBytes) {
        throw const ApiFalha('Escolha um arquivo não vazio de até 5 MB.');
      }
      final bytes = await arquivo.readAsBytes();
      if (bytes.isEmpty || bytes.length > _limiteBytes) {
        throw const ApiFalha('Escolha um arquivo não vazio de até 5 MB.');
      }
      if (!mounted) return;
      final confirmou = await revisarAcao(
        context,
        titulo: 'Revisar anexo de suporte',
        item: arquivo.name,
        efeito: 'O arquivo será enviado ao atendimento junto ao chamado.',
        confirmar: 'Enviar ao suporte',
        icone: Icons.attach_file_rounded,
        dados: [('Tamanho', formatarBytes(bytes.length))],
      );
      if (!confirmou || !mounted) return;
      await widget.api.enviarAnexo(
        '${widget.rota}/$_operacao',
        bytes,
        arquivo.name,
        mensagemId: widget.mensagemId,
      );
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final arquivo = _arquivo;
    return PopScope(
      canPop: !_ocupado,
      child: Scaffold(
        appBar: AppBar(
          title: Text(
            widget.atendimento ? 'Anexar ao atendimento' : 'Anexar ao chamado',
          ),
        ),
        body: ColunaCentral(
          largura: 680,
          children: [
            const Aviso('Envie um arquivo de até 5 MB.'),
            if (widget.atendimento)
              Aviso(
                widget.notaInterna
                    ? 'O arquivo ficará vinculado à nota interna.'
                    : 'O solicitante poderá consultar este arquivo.',
              ),
            if (arquivo != null)
              ListTile(
                contentPadding: EdgeInsets.zero,
                title: Text(arquivo.name),
                subtitle: Text(formatarBytes(_tamanho!)),
              ),
            const SizedBox(height: 12),
            OutlinedButton.icon(
              onPressed: _ocupado ? null : _escolher,
              icon: const Icon(Icons.folder_open_outlined),
              label: Text(
                arquivo == null ? 'Escolher arquivo' : 'Trocar arquivo',
              ),
            ),
            const SizedBox(height: 12),
            if (_erro case final String erro) Aviso(erro, erro: true),
            if (arquivo != null)
              AcaoPrincipal(
                'Confirmar envio',
                ocupado: _ocupado,
                acao: () => _enviar(arquivo),
              ),
          ],
        ),
      ),
    );
  }
}

class _DetalheAnexoChamado extends StatefulWidget {
  const _DetalheAnexoChamado({
    required this.api,
    required this.rota,
    required this.item,
  });
  final ParallelMeApi api;
  final String rota;
  final Dados item;

  @override
  State<_DetalheAnexoChamado> createState() => _DetalheAnexoChamadoState();
}

class _DetalheAnexoChamadoState extends State<_DetalheAnexoChamado> {
  bool _ocupado = false;
  String? _erro;

  Future<void> _baixar() async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final id = Uri.encodeComponent(widget.item['anexoChamadoId'] as String);
      final bytes = await widget.api.baixarArquivoAutenticado(
        '${widget.rota}/$id',
      );
      if (!mounted) return;
      final limpo = (widget.item['nomeArquivo'] as String)
          .replaceAll(RegExp(r'[<>:"/\\|?*\x00-\x1F]'), '_')
          .replaceAll(RegExp(r'[. ]+$'), '')
          .trim();
      final nome = limpo.isEmpty ? 'anexo' : limpo;
      final destino = kIsWeb
          ? await FileSaver.instance.saveFile(
              name: nome,
              bytes: bytes,
              includeExtension: false,
              mimeType: MimeType.other,
            )
          : await FileSaver.instance.saveAs(
              name: nome,
              bytes: bytes,
              includeExtension: false,
              mimeType: MimeType.other,
            );
      if (mounted && destino != null && destino.isNotEmpty) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(kIsWeb ? 'Download iniciado.' : 'Arquivo salvo.'),
          ),
        );
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final item = widget.item;
    return Scaffold(
      appBar: AppBar(title: const Text('Detalhe do anexo')),
      body: ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  item['nomeArquivo'] as String,
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                Text(formatarBytes(item['tamanhoBytes'] as num)),
                if (item['dataEnvio'] case final String data)
                  Text('Enviado em ${horarioFormatado(context, data)}'),
                if (item['notaInterna'] == true)
                  const Text('Vinculado a uma nota interna'),
                const SizedBox(height: 12),
                AcaoPrincipal('Baixar anexo', ocupado: _ocupado, acao: _baixar),
              ],
            ),
          ),
          if (_erro case final String erro) Aviso(erro, erro: true),
        ],
      ),
    );
  }
}
