#define NOMINMAX
#include <windows.h>
#include <wrl/client.h>
#include <d3d11.h>
#include <d3dcompiler.h>
#include <vector>
#include <algorithm>
#include <cstring>
using Microsoft::WRL::ComPtr;

struct Renderer {
    ComPtr<ID3D11Device> gpu;
    ComPtr<ID3D11DeviceContext> ctx;
    ComPtr<ID3D11ComputeShader> shader;
    ComPtr<ID3D11Buffer> params;
    ComPtr<ID3D11SamplerState> linear;
    ComPtr<ID3D11Texture2D> render,readback,backdrop,minutes,minuteRead;
    ComPtr<ID3D11ShaderResourceView> digits,desk;
    ComPtr<ID3D11UnorderedAccessView> out,minuteOut;
    int n=0;
    void check(HRESULT hr){ if(FAILED(hr)) throw hr; }
    ComPtr<ID3D11Texture2D> texture(int w,int h,DXGI_FORMAT format,UINT bind,const void* data=nullptr){
        D3D11_TEXTURE2D_DESC d={}; d.Width=w;d.Height=h;d.ArraySize=d.MipLevels=d.SampleDesc.Count=1;
        d.Format=format;d.BindFlags=bind;
        if(!bind){d.Usage=D3D11_USAGE_STAGING;d.CPUAccessFlags=D3D11_CPU_ACCESS_READ;}
        if(bind&D3D11_BIND_RENDER_TARGET){d.MipLevels=0;d.MiscFlags=D3D11_RESOURCE_MISC_GENERATE_MIPS;}
        D3D11_SUBRESOURCE_DATA init={data,(UINT)w*4,0};
        ComPtr<ID3D11Texture2D> tex;
        check(gpu->CreateTexture2D(&d,data?&init:nullptr,&tex));
        return tex;
    }
    void init(const char* code,int length,float* atlas,int w,int h,char* log){
        D3D_FEATURE_LEVEL level=D3D_FEATURE_LEVEL_11_0;
        check(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,&level,1,D3D11_SDK_VERSION,&gpu,nullptr,&ctx));
        if(!memcmp(code,"DXBC",4))check(gpu->CreateComputeShader(code,length,nullptr,&shader)); else {
        ComPtr<ID3DBlob> blob,errors;
        auto hr=D3DCompile(code,length,"Glass.hlsl",nullptr,nullptr,"main","cs_5_0",D3DCOMPILE_OPTIMIZATION_LEVEL1,0,&blob,&errors);
        if(errors)strncpy_s(log,4096,(const char*)errors->GetBufferPointer(),_TRUNCATE);
        check(hr);
        check(gpu->CreateComputeShader(blob->GetBufferPointer(),blob->GetBufferSize(),nullptr,&shader));
        }
        D3D11_BUFFER_DESC b={};b.ByteWidth=(184+1440*4)*sizeof(float);b.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
        check(gpu->CreateBuffer(&b,nullptr,&params));
        D3D11_SAMPLER_DESC s={};s.Filter=D3D11_FILTER_MIN_MAG_MIP_LINEAR;
        s.AddressU=s.AddressV=s.AddressW=D3D11_TEXTURE_ADDRESS_CLAMP;s.MaxLOD=D3D11_FLOAT32_MAX;
        s.ComparisonFunc=D3D11_COMPARISON_NEVER;
        check(gpu->CreateSamplerState(&s,&linear));
        auto tex=texture(w,h,DXGI_FORMAT_R32_FLOAT,D3D11_BIND_SHADER_RESOURCE,atlas);
        check(gpu->CreateShaderResourceView(tex.Get(),nullptr,&digits));
    }
    void frame(int width,const void* source,float* constants,void* dest,int stride,float* hit){
        if(width!=n){
            n=width;
            render=texture(n,n,DXGI_FORMAT_R8G8B8A8_UNORM,D3D11_BIND_UNORDERED_ACCESS);
            readback=texture(n,n,DXGI_FORMAT_R8G8B8A8_UNORM,0);
            minutes=texture(n,n,DXGI_FORMAT_R32_FLOAT,D3D11_BIND_UNORDERED_ACCESS);
            minuteRead=texture(n,n,DXGI_FORMAT_R32_FLOAT,0);
            check(gpu->CreateUnorderedAccessView(minutes.Get(),nullptr,minuteOut.ReleaseAndGetAddressOf()));
            backdrop=texture(n,n,DXGI_FORMAT_R8G8B8A8_UNORM,D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_RENDER_TARGET);
            check(gpu->CreateUnorderedAccessView(render.Get(),nullptr,out.ReleaseAndGetAddressOf()));
            check(gpu->CreateShaderResourceView(backdrop.Get(),nullptr,desk.ReleaseAndGetAddressOf()));
        }
        if(source){ctx->UpdateSubresource(backdrop.Get(),0,nullptr,source,n*4,0);ctx->GenerateMips(desk.Get());}
        ctx->UpdateSubresource(params.Get(),0,nullptr,constants,0,0);
        ctx->CSSetShader(shader.Get(),nullptr,0);
        ID3D11ShaderResourceView* inputs[]={digits.Get(),desk.Get()};
        ctx->CSSetShaderResources(0,2,inputs);
        ctx->CSSetConstantBuffers(0,1,params.GetAddressOf());
        ctx->CSSetSamplers(0,1,linear.GetAddressOf());
        ID3D11UnorderedAccessView* targets[]={out.Get(),minuteOut.Get()};
        ctx->CSSetUnorderedAccessViews(0,2,targets,nullptr);
        ctx->Dispatch((n+7)/8,(n+7)/8,1);
        ctx->ClearState();
        ctx->CopyResource(readback.Get(),render.Get());
        ctx->CopyResource(minuteRead.Get(),minutes.Get());
        D3D11_MAPPED_SUBRESOURCE m;
        check(ctx->Map(readback.Get(),0,D3D11_MAP_READ,0,&m));
        for(int y=0;y<n;y++) memcpy((BYTE*)dest+y*stride,(BYTE*)m.pData+y*m.RowPitch,n*4);
        ctx->Unmap(readback.Get(),0);
        check(ctx->Map(minuteRead.Get(),0,D3D11_MAP_READ,0,&m));
        for(int y=0;y<n;y++) memcpy(hit+y*n,(BYTE*)m.pData+y*m.RowPitch,n*4);
        ctx->Unmap(minuteRead.Get(),0);
    }
};
static Renderer renderer;
extern "C" __declspec(dllexport) int InitGlass(const char* code,int len,float* atlas,int width,int height,char* log){
    try { renderer.init(code,len,atlas,width,height,log);return 0; }catch(HRESULT e){return e;}
}
extern "C" __declspec(dllexport) int RenderClock(int n,const void* source,float* cb,void* dst,int stride,float* hit){
    try{ renderer.frame(n,source,cb,dst,stride,hit);return 0; }catch(HRESULT e){return e;}
}
