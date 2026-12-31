import 'dart:js_interop';
import 'dart:typed_data';

import 'package:flutter/widgets.dart';
import 'package:web/web.dart' as web;

class ReprodutorWeb extends StatefulWidget {
  const ReprodutorWeb({
    super.key,
    required this.bytes,
    required this.formato,
    required this.nome,
    required this.falhou,
  });

  final Uint8List bytes;
  final String formato;
  final String nome;
  final VoidCallback falhou;

  @override
  State<ReprodutorWeb> createState() => _ReprodutorWebState();
}

class _ReprodutorWebState extends State<ReprodutorWeb> {
  web.HTMLMediaElement? _elemento;
  String? _url;
  bool get _audio => widget.formato.startsWith('audio/');

  void _montar(Object objeto) {
    if (!mounted) return;
    final elemento = objeto as web.HTMLMediaElement;
    final arquivo = web.Blob(
      <JSAny>[widget.bytes.toJS].toJS,
      web.BlobPropertyBag(type: widget.formato),
    );
    final url = web.URL.createObjectURL(arquivo);
    _elemento = elemento;
    _url = url;
    elemento
      ..controls = true
      ..preload = 'metadata'
      ..setAttribute('aria-label', widget.nome)
      ..style.width = '100%'
      ..style.height = '100%'
      ..onerror = ((web.Event _) {
        if (mounted) widget.falhou();
      }).toJS;
    if (!_audio) elemento.setAttribute('playsinline', '');
    elemento.src = url;
  }

  @override
  void dispose() {
    _elemento
      ?..onerror = null
      ..pause()
      ..removeAttribute('src')
      ..load();
    if (_url case final String url) web.URL.revokeObjectURL(url);
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final player = HtmlElementView.fromTagName(
      tagName: _audio ? 'audio' : 'video',
      onElementCreated: _montar,
    );
    return _audio
        ? SizedBox(height: 64, child: player)
        : AspectRatio(aspectRatio: 16 / 9, child: player);
  }
}
