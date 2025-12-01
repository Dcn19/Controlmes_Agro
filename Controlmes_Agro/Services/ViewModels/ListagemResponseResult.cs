// Services/ViewModels/ListagemResponseResult.cs
namespace Controlmes_Agro.Services.ViewModels
{
    public class ListagemResponseResult<T>
    {
        public int TotalItems { get; set; }
        public int PageSize { get; set; }
        public int PageIndex { get; set; }
        public List<T> Data { get; set; } = new();
    }
}

