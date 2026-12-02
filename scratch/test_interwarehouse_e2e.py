import os
import re

from test_interwarehouse_http import get, login, post, token


ORDER_ID = "TEST_HTTP_DH"
INTERWAREHOUSE_SHIPPER_ID = os.environ["SDMS_TEST_IWS_ID"]


def submit(opener, page, action, values, expected_form):
    _, _, html = get(opener, page)
    values["__RequestVerificationToken"] = token(html)
    final_url, status, html = post(opener, action, values)
    assert status == 200, (action, status)
    assert "AccessDenied" not in final_url and "/Identity/Account/Login" not in final_url, (action, final_url)
    assert expected_form in html, (action, expected_form)
    return html


def main():
    admin = login("testadmin@sdms.local")
    warehouse = login("0900000011")
    interwarehouse = login("0900000012")

    if os.environ.get("SDMS_E2E_RESUME") != "1":
        submit(
            admin,
            "/Admin/WarehouseTransfers",
            "/Admin/CreateWarehouseTransfer",
            {
                "maDonHang": ORDER_ID,
                "maKhoDich": "TEST_KHO_BHTTP",
                "maShipperLienKho": INTERWAREHOUSE_SHIPPER_ID,
                "ghiChu": "E2E chặng 1",
            },
            "CreateWarehouseTransfer",
        )

    submit(
        warehouse,
        "/Warehouse/Transfers",
        "/Warehouse/ConfirmTransferExport",
        {"maDonHang": ORDER_ID},
        "ConfirmTransferExport",
    )

    submit(
        interwarehouse,
        "/InterWarehouse/Index",
        "/InterWarehouse/AcceptTransfer",
        {"maDonHang": ORDER_ID},
        "AcceptTransfer",
    )

    submit(
        interwarehouse,
        "/InterWarehouse/Index",
        "/InterWarehouse/ConfirmHandover",
        {"maDonHang": ORDER_ID, "soKienThucNhan": "4", "moTa": "Thiếu 1 kiện E2E"},
        "ConfirmHandover",
    )

    _, _, html = get(admin, "/Admin/WarehouseTransfers")
    match = re.search(r'name="maLenhChuyen" value="([^"]+)"', html)
    assert match, "Không tìm thấy lệnh đang chờ xử lý sai lệch"
    submit(
        admin,
        "/Admin/WarehouseTransfers",
        "/Admin/ResolveTransferDiscrepancy",
        {"maLenhChuyen": match.group(1), "huongXuLy": "Chấp nhận nhập 4 kiện thực nhận"},
        "CreateWarehouseTransfer",
    )

    submit(
        warehouse,
        "/Warehouse/Transfers",
        "/Warehouse/ConfirmTransferReceipt",
        {"maDonHang": ORDER_ID, "viTri": "B-HTTP-01"},
        "ConfirmTransferReceipt",
    )

    submit(
        admin,
        "/Admin/WarehouseTransfers",
        "/Admin/CreateWarehouseTransfer",
        {
            "maDonHang": ORDER_ID,
            "maKhoDich": "TEST_KHO_HTTP",
            "maShipperLienKho": INTERWAREHOUSE_SHIPPER_ID,
            "ghiChu": "E2E chặng 2",
        },
        "CreateWarehouseTransfer",
    )

    print("PASS: create -> export -> pickup -> shortage -> resolve -> receive -> next leg")


if __name__ == "__main__":
    main()
