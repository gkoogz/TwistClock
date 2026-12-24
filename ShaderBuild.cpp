#include <d3dcompiler.h>
#include <cstdio>
int main(){
    ID3DBlob* code=nullptr,*errors=nullptr;
    auto hr=D3DCompileFromFile(L"Glass.hlsl",0,0,"main","cs_5_0",D3DCOMPILE_OPTIMIZATION_LEVEL1,0,&code,&errors);
    if(errors)printf("%s",(char*)errors->GetBufferPointer());
    if(FAILED(hr))return 1;
    FILE* out=nullptr;if(fopen_s(&out,"Glass.cso","wb")!=0)return 2;
    fwrite(code->GetBufferPointer(),1,code->GetBufferSize(),out);
    fclose(out);return 0;
}
