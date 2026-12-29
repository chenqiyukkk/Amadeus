// One bounded 5-second mono PCM buffer on stdin, UTF-8 draft on stdout.
// The host owns recording, confirmation, cancellation and the lifetime of this job.
#define NOMINMAX
#include <windows.h>
#include <fcntl.h>
#include <io.h>
#include <cstdio>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <memory>
#include <string>
#include <vector>
#include "whisper.h"

static void quiet(enum ggml_log_level, const char *, void *) {}

static int transcribe(const char *language) {
    if (_isatty(_fileno(stdin)) || _isatty(_fileno(stdout))) return 2;
    _setmode(_fileno(stdin), _O_BINARY);
    _setmode(_fileno(stdout), _O_BINARY);
    std::vector<int16_t> raw(16000 * 5);
    if (std::fread(raw.data(), sizeof(int16_t), raw.size(), stdin) != raw.size() ||
        std::getc(stdin) != EOF || std::ferror(stdin)) return 3;
    std::vector<float> audio(raw.size());
    for (size_t i = 0; i < raw.size(); ++i) audio[i] = raw[i] / 32768.0f;

    wchar_t exe[32768];
    DWORD size = GetModuleFileNameW(nullptr, exe, 32768);
    if (!size || size >= 32768) return 4;
    auto model = std::filesystem::path(exe).parent_path() / L"whisper.bin";
    std::ifstream file(model, std::ios::binary | std::ios::ate);
    if (!file || file.tellg() <= 0 || file.tellg() > 64 * 1024 * 1024) return 4;
    std::vector<char> bytes(static_cast<size_t>(file.tellg()));
    file.seekg(0);
    if (!file.read(bytes.data(), bytes.size())) return 4;
    whisper_log_set(quiet, nullptr);
    auto opts = whisper_context_default_params();
    opts.use_gpu = false;
    auto release = &whisper_free;
    std::unique_ptr<whisper_context, decltype(release)> ctx(
        whisper_init_from_buffer_with_params(bytes.data(), bytes.size(), opts), release);
    if (!ctx) return 5;
    bytes.clear();
    bytes.shrink_to_fit();
    auto p = whisper_full_default_params(WHISPER_SAMPLING_GREEDY);
    p.n_threads = 4;
    p.translate = false;
    p.no_context = true;
    p.no_timestamps = true;
    p.single_segment = true;
    p.print_special = p.print_progress = p.print_realtime = p.print_timestamps = false;
    p.language = language;
    p.suppress_nst = true;
    p.greedy.best_of = 1;
    p.max_tokens = 80;
    p.temperature_inc = 0;
    if (whisper_full(ctx.get(), p, audio.data(), static_cast<int>(audio.size()))) return 6;
    std::string text;
    for (int i = 0; i < whisper_full_n_segments(ctx.get()); ++i) {
        auto segment = whisper_full_get_segment_text(ctx.get(), i);
        if (segment) text += segment;
    }
    if (text.empty() || text.size() > 4096) return 7;
    return std::fwrite(text.data(), 1, text.size(), stdout) == text.size() ? 0 : 8;
}

int main(int argc, char ** argv) {
    if (argc != 2 || (std::strcmp(argv[1], "ja") && std::strcmp(argv[1], "zh"))) return 1;
    try { return transcribe(argv[1]); } catch (...) { return 9; }
}
