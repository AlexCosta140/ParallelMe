import 'dart:async';
import 'dart:ui' as ui;

import 'package:file_saver/file_saver.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_tts/flutter_tts.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'episodio_roteiro.dart';
import 'episodio_video.dart';
import 'preferencias_visuais.dart';

class EpisodiosRealidadeTela extends StatefulWidget {
  const EpisodiosRealidadeTela({
    super.key,
    required this.api,
    required this.rotaMarcos,
    required this.vidaNome,
  });

  final ParallelMeApi api;
  final String rotaMarcos;
  final String vidaNome;

  @override
  State<EpisodiosRealidadeTela> createState() => _EpisodiosRealidadeTelaState();
}

class _EpisodiosRealidadeTelaState extends State<EpisodiosRealidadeTela> {
  final _selecionados = <String>{};
  bool _abrindo = false;
  bool _descricoes = false;
  String? _erro;

  Future<void> _abrir() async {
    if (_selecionados.isEmpty || _abrindo) return;
    setState(() {
      _abrindo = true;
      _erro = null;
    });
    final identificadores = _selecionados.toList(growable: false);
    Future<List<Dados>> obterMarcos() => Future.wait([
      for (final id in identificadores)
        widget.api.obter('${widget.rotaMarcos}/$id'),
    ]);
    try {
      final marcos = await obterMarcos();
      if (!mounted) return;
      marcos.sort((a, b) {
        final porData = (a['dataMarco'] as String).compareTo(
          b['dataMarco'] as String,
        );
        return porData == 0
            ? (a['titulo'] as String).compareTo(b['titulo'] as String)
            : porData;
      });
      final roteiro = RoteiroEpisodio(
        realidade: widget.vidaNome,
        incluirDescricoes: _descricoes,
        marcos: [
          for (final marco in marcos)
            MarcoEpisodio(
              titulo: marco['titulo'] as String,
              descricao: marco['descricao'] as String? ?? '',
              data: dataPreferida(
                context,
                DateTime.parse(marco['dataMarco'] as String),
              ),
            ),
        ],
      );
      final versoes = {
        for (final marco in marcos) marco['marcoId']: marco['versao'],
      };
      await Navigator.of(context).push<void>(
        MaterialPageRoute(
          builder: (_) => _PreviaEpisodioTela(
            roteiro: roteiro,
            verificarFontes: () async {
              final atuais = await obterMarcos();
              if (atuais.any(
                (marco) => versoes[marco['marcoId']] != marco['versao'],
              )) {
                throw const ApiFalha(
                  'Um dos marcos mudou. Volte e gere uma nova prévia.',
                );
              }
            },
          ),
        ),
      );
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Criar episódio')),
    body: ListaPaginada(
      api: widget.api,
      rota: widget.rotaMarcos,
      vazia: 'Adicione um marco pessoal na linha do tempo para criar seu primeiro episódio.',
      cabecalho: [
        const Text(
          'Escolha até quatro marcos. Eles aparecem por ordem de data.',
        ),
        SwitchListTile(
          contentPadding: EdgeInsets.zero,
          title: const Text('Incluir descrições dos marcos'),
          value: _descricoes,
          onChanged: _abrindo
              ? null
              : (valor) => setState(() => _descricoes = valor),
        ),
        Align(
          alignment: Alignment.centerLeft,
          child: FilledButton.icon(
            onPressed: _abrindo || _selecionados.isEmpty ? null : _abrir,
            icon: const Icon(Icons.play_arrow_rounded),
            label: Text('Prévia · ${_selecionados.length}/4'),
          ),
        ),
        if (_abrindo) const LinearProgressIndicator(),
        if (_erro case final String erro) Aviso(erro, erro: true),
        const SizedBox(height: 8),
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: CheckboxListTile(
                value: _selecionados.contains(item['marcoId']),
                onChanged:
                    _abrindo ||
                        (_selecionados.length >= 4 &&
                            !_selecionados.contains(item['marcoId']))
                    ? null
                    : (marcado) => setState(() {
                        final id = item['marcoId'] as String;
                        if (marcado == true) {
                          _selecionados.add(id);
                        } else {
                          _selecionados.remove(id);
                        }
                      }),
                title: Text(item['titulo'] as String),
                subtitle: Text(
                  dataPreferida(
                    context,
                    DateTime.parse(item['dataMarco'] as String),
                  ),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}

class _PreviaEpisodioTela extends StatefulWidget {
  const _PreviaEpisodioTela({
    required this.roteiro,
    required this.verificarFontes,
  });

  final RoteiroEpisodio roteiro;
  final Future<void> Function() verificarFontes;

  @override
  State<_PreviaEpisodioTela> createState() => _PreviaEpisodioTelaState();
}

class _PreviaEpisodioTelaState extends State<_PreviaEpisodioTela>
    with SingleTickerProviderStateMixin, WidgetsBindingObserver {
  late final _controle =
      AnimationController(vsync: this, duration: widget.roteiro.duracao)
        ..addListener(_atualizarCena)
        ..addStatusListener((status) {
          if (status == AnimationStatus.completed) {
            unawaited(_pararNarracao());
            if (mounted) setState(() {});
          }
        });
  final _voz = FlutterTts();
  Future<ui.Image>? _carregando;
  ui.Image? _fundo;
  String? _erro;
  bool _narrar = false;
  bool _exportando = false;
  bool _cancelada = false;
  double _progresso = 0;
  int _cenaAtual = -1;
  int _tokenNarracao = 0;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _carregando = _abrirFundo();
  }

  Future<ui.Image> _abrirFundo() async {
    final fundo = await abrirFundoEpisodio();
    if (mounted) {
      _fundo = fundo;
    } else {
      fundo.dispose();
    }
    return fundo;
  }

  void _atualizarCena() {
    if (!_narrar || !_controle.isAnimating) return;
    final cena = widget.roteiro
        .posicao(_controle.value * widget.roteiro.segundos)
        .indice;
    if (cena != _cenaAtual) {
      _cenaAtual = cena;
      unawaited(_lerCena(cena));
    }
  }

  Future<void> _lerCena(int indice) async {
    final token = ++_tokenNarracao;
    final cena = widget.roteiro.cenas[indice];
    try {
      await _voz.stop();
      await _voz.setLanguage('pt-BR');
      if (!mounted || token != _tokenNarracao || !_narrar) return;
      await _voz.speak(
        [cena.titulo, if (cena.descricao.isNotEmpty) cena.descricao].join('. '),
      );
    } catch (_) {
      if (mounted && token == _tokenNarracao) {
        setState(() {
          _narrar = false;
          _erro = 'A narração está indisponível neste aparelho.';
        });
      }
    }
  }

  Future<void> _pararNarracao() async {
    _tokenNarracao++;
    _cenaAtual = -1;
    try {
      await _voz.stop();
    } catch (_) {
      // A reprodução visual independe da voz do aparelho.
    }
  }

  void _reproduzir() {
    if (_controle.isAnimating) {
      _controle.stop();
      unawaited(_pararNarracao());
    } else {
      if (_controle.isCompleted) _controle.value = 0;
      _controle.forward();
    }
    setState(() {});
  }

  Future<void> _exportar() async {
    final fundo = _fundo;
    if (fundo == null || _exportando) return;
    _controle.stop();
    unawaited(_pararNarracao());
    setState(() {
      _exportando = true;
      _cancelada = false;
      _progresso = 0;
      _erro = null;
    });
    try {
      await widget.verificarFontes();
      if (!mounted || _cancelada) return;
      final video = await exportarEpisodio(
        widget.roteiro,
        fundo,
        cancelada: () => !mounted || _cancelada,
        progredir: (valor) {
          if (mounted && (valor - _progresso >= .02 || valor == 1)) {
            setState(() => _progresso = valor);
          }
        },
      );
      if (!mounted || _cancelada) return;
      final destino = kIsWeb
          ? await FileSaver.instance.saveFile(
              name: 'ParallelMe-episodio',
              bytes: video.bytes,
              fileExtension: video.extensao,
              mimeType: MimeType.custom,
              customMimeType: video.mimeType,
            )
          : await FileSaver.instance.saveAs(
              name: 'ParallelMe-episodio',
              bytes: video.bytes,
              fileExtension: video.extensao,
              mimeType: MimeType.custom,
              customMimeType: video.mimeType,
            );
      if (mounted && destino != null && destino.isNotEmpty) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(kIsWeb ? 'Download iniciado.' : 'Episódio salvo.'),
          ),
        );
      }
    } on ExportacaoEpisodioCancelada {
      // O arquivo incompleto é descartado pelo exportador.
    } catch (erro) {
      if (mounted && !_cancelada) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) {
        setState(() => _exportando = false);
      } else {
        fundo.dispose();
      }
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.hidden ||
        state == AppLifecycleState.paused ||
        state == AppLifecycleState.detached) {
      _controle.stop();
      if (kIsWeb) _cancelada = true;
      unawaited(_pararNarracao());
      if (mounted) setState(() {});
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _cancelada = true;
    _controle.dispose();
    unawaited(_pararNarracao());
    if (!_exportando) _fundo?.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_exportando,
    child: Scaffold(
      appBar: AppBar(title: const Text('Prévia do episódio')),
      body: FutureBuilder<ui.Image>(
        future: _carregando,
        builder: (context, estado) {
          if (estado.hasError) {
            return ColunaCentral(
              children: [
                const Aviso(
                  'Não foi possível carregar o fundo do episódio.',
                  erro: true,
                ),
                TextButton(
                  onPressed: () => setState(() => _carregando = _abrirFundo()),
                  child: const Text('Tentar novamente'),
                ),
              ],
            );
          }
          final fundo = estado.data;
          if (fundo == null) {
            return const Center(child: CircularProgressIndicator());
          }
          return ColunaCentral(
            largura: 640,
            children: [
              Center(
                child: ConstrainedBox(
                  constraints: const BoxConstraints(maxWidth: 330),
                  child: AspectRatio(
                    aspectRatio: 9 / 16,
                    child: ClipRRect(
                      borderRadius: BorderRadius.circular(16),
                      child: AnimatedBuilder(
                        animation: _controle,
                        builder: (_, _) => CustomPaint(
                          painter: QuadroEpisodio(
                            widget.roteiro,
                            fundo,
                            _controle.value * widget.roteiro.segundos,
                          ),
                        ),
                      ),
                    ),
                  ),
                ),
              ),
              const SizedBox(height: 10),
              Text('Vertical · ${widget.roteiro.segundos} segundos'),
              SwitchListTile(
                contentPadding: EdgeInsets.zero,
                title: const Text('Narração durante a prévia'),
                subtitle: const Text(
                  'A voz toca na prévia. O arquivo contém as cenas e legendas.',
                ),
                value: _narrar,
                onChanged: _exportando
                    ? null
                    : (valor) {
                        setState(() => _narrar = valor);
                        if (valor) {
                          _atualizarCena();
                        } else {
                          unawaited(_pararNarracao());
                        }
                      },
              ),
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  OutlinedButton.icon(
                    onPressed: _exportando ? null : _reproduzir,
                    icon: Icon(
                      _controle.isAnimating ? Icons.pause : Icons.play_arrow,
                    ),
                    label: Text(
                      _controle.isAnimating ? 'Pausar' : 'Reproduzir',
                    ),
                  ),
                  FilledButton.icon(
                    onPressed: _exportando ? null : _exportar,
                    icon: const Icon(Icons.download_rounded),
                    label: const Text('Salvar vídeo'),
                  ),
                  if (_exportando)
                    TextButton(
                      onPressed: _cancelada
                          ? null
                          : () => setState(() => _cancelada = true),
                      child: const Text('Cancelar'),
                    ),
                ],
              ),
              if (_exportando) ...[
                const SizedBox(height: 12),
                LinearProgressIndicator(
                  value: _progresso == 0 ? null : _progresso,
                ),
                const Text('Mantenha esta tela aberta durante a exportação.'),
              ],
              if (_erro case final String erro) ...[
                const SizedBox(height: 12),
                Aviso(erro, erro: true),
              ],
            ],
          );
        },
      ),
    ),
  );
}
