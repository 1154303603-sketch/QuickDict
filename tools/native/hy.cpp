// CPU worker. One UTF-8 hex request and response per line, never a network service.
#include "llama.h"
#include <algorithm>
#include <iostream>
#include <string>
#include <thread>
#include <vector>

static std::string translate(llama_model *model, llama_context *ctx, const std::string &text) {
    llama_memory_clear(llama_get_memory(ctx), true);
    const auto *vocab = llama_model_get_vocab(model);
    const llama_chat_message message{"user", text.c_str()};
    const auto *tmpl = llama_model_chat_template(model, nullptr);
    std::vector<char> prompt(text.size()+4096);
    int len = llama_chat_apply_template(tmpl ? tmpl : "hunyuan-dense", &message, 1, true, prompt.data(), prompt.size());
    if (len < 0) len = llama_chat_apply_template("hunyuan-dense", &message, 1, true, prompt.data(), prompt.size());
    if (len <= 0 || len >= (int)prompt.size()) return {};
    std::vector<llama_token> tokens(2048);
    int n = llama_tokenize(vocab, prompt.data(), len, tokens.data(), tokens.size(), true, true);
    if (n <= 0) return {};
    for (int i=0; i<n; i+=256)
        if (llama_decode(ctx, llama_batch_get_one(tokens.data()+i, std::min(n-i,256)))) return {};
    std::string result;
    auto *sampler = llama_sampler_init_greedy();
    for (int i=0; i<1024; ++i) {
        auto token = llama_sampler_sample(sampler,ctx,-1);
        if (llama_vocab_is_eog(vocab,token)) break;
        char piece[1024];
        int count = llama_token_to_piece(vocab,token,piece,sizeof(piece),0,false);
        if (count<0 || llama_decode(ctx,llama_batch_get_one(&token,1))) { result.clear(); break; }
        result.append(piece,count);
    }
    llama_sampler_free(sampler);
    return result;
}
int main() {
    llama_log_set([](ggml_log_level,const char*,void*){},nullptr);
    llama_backend_init();
    auto mp=llama_model_default_params();
    mp.n_gpu_layers=0;
    auto *model=llama_model_load_from_file("model.gguf",mp);
    if (!model) return 1;
    auto cp=llama_context_default_params();
    cp.n_ctx=3072; cp.n_batch=256; cp.n_ubatch=256;
    cp.n_threads=cp.n_threads_batch=std::max(1u,std::min(4u,std::thread::hardware_concurrency()/2));
    auto *ctx=llama_init_from_model(model,cp);
    if (!ctx) return 2;
    std::cout<<"ready"<<std::endl;
    std::string line;
    const std::string hex="0123456789ABCDEF";
    while (std::getline(std::cin,line)) {
        if (line.size()%2 || line.size()>16384) return 3;
        std::string text;
        for (size_t i=0;i<line.size();i+=2) {
            auto a=hex.find(line[i]),b=hex.find(line[i+1]);
            if (a>=16 || b>=16) return 4;
            text.push_back(char(a*16+b));
        }
        if(text.size()<3 || (text[0]!='Z' && text[0]!='E') || text[1]!=':')return 5;
        std::string prompt="将以下文本翻译为";
        prompt+=text[0]=='Z'?"中文":"英文";
        prompt+="，注意只需要输出翻译后的结果，不要额外解释：\n\n";
        prompt+=text.substr(2);
        for (unsigned char c: translate(model,ctx,prompt)) std::cout<<hex[c>>4]<<hex[c&15];
        std::cout<<std::endl;
    }
    llama_free(ctx);
    llama_model_free(model);
    llama_backend_free();
}
