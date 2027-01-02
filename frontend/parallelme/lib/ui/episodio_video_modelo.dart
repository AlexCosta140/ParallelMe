import 'dart:typed_data';

class VideoEpisodio {
  const VideoEpisodio(this.bytes, this.extensao, this.mimeType);

  final Uint8List bytes;
  final String extensao;
  final String mimeType;
}

class ExportacaoEpisodioCancelada implements Exception {
  const ExportacaoEpisodioCancelada();
}
